using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests;

public sealed class OpcUaServerControllerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");
    private readonly SqliteConfigurationStore store;
    private readonly OpcUaServerConfiguration configuration = new(Guid.NewGuid(), 4840, 100, 100, new([], []));
    private readonly ServerFaultChannel faults = new();
    private readonly Factory factory = new();
    private readonly Scheduler scheduler = new();
    private readonly OpcUaServerController controller;

    public OpcUaServerControllerTests()
    {
        store = new SqliteConfigurationStore(Path.Combine(directory.FullName, "test.db"));
        store.Initialize();
        controller = new OpcUaServerController(configuration.Id, new SignalCatalog(store), factory,
            scheduler, faults, TimeProvider.System);
    }

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task PublicationFaultIsReportedOnceAndStopsOnlyAfterUnregistration()
    {
        await controller.StartAsync(configuration, default);
        var server = Assert.Single(factory.Servers);
        var sink = scheduler.Destination;
        Parallel.For(0, 32, _ => sink.Submit(Guid.NewGuid(), [default]));
        var calls = server.Calls;
        sink.Submit(Guid.NewGuid(), [default]);
        Assert.Equal(calls, server.Calls);
        Assert.True(faults.Reader.TryRead(out var fault));
        Assert.False(faults.Reader.TryRead(out _));
        Assert.Equal(controller.Status.InstanceId, fault.InstanceId);
        Assert.False(server.Disposed);

        var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        scheduler.Drain = drained.Task;
        var handling = controller.HandleFaultAsync(fault, default);
        Assert.Equal(OpcUaServerState.Stopping, controller.Status.State);
        Assert.False(server.Disposed);
        drained.SetResult();
        await handling;
        Assert.True(server.Disposed);
        Assert.Equal(OpcUaServerState.Faulted, controller.Status.State);
        Assert.Equal(fault.Error.Message, controller.Status.Error);
    }

    [Fact]
    public async Task DelayedFaultCannotStopNewInstance()
    {
        await controller.StartAsync(configuration, default);
        scheduler.Destination.Submit(Guid.NewGuid(), [default]);
        Assert.True(faults.Reader.TryRead(out var oldFault));
        await controller.StopAsync(default);
        await controller.StartAsync(configuration, default);
        await controller.HandleFaultAsync(oldFault, default);

        Assert.NotEqual(oldFault.InstanceId, controller.Status.InstanceId);
        Assert.Equal(OpcUaServerState.Running, controller.Status.State);
        Assert.False(factory.Servers[1].Disposed);
        scheduler.Destination.Submit(Guid.NewGuid(), [default]);
        Assert.True(faults.Reader.TryRead(out var newFault));
        Assert.Equal(controller.Status.InstanceId, newFault.InstanceId);
        await controller.HandleFaultAsync(newFault, default);
        Assert.True(factory.Servers[1].Disposed);
    }

    [Fact]
    public async Task DeleteWaitsForStartupAndPreventsQueuedRestart()
    {
        await store.SaveServerAsync(configuration, default);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Ready = ready.Task;
        var start = controller.StartAsync(configuration, default);
        var deletion = controller.DeleteAsync(store, default);
        Assert.Equal(OpcUaServerState.Starting, controller.Status.State);
        Assert.False(deletion.IsCompleted);
        ready.SetResult();
        await Task.WhenAll(start, deletion);

        Assert.True(Assert.Single(factory.Servers).Disposed);
        Assert.Empty(await store.LoadServersAsync(default));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => controller.StartAsync(configuration, default));
    }

    [Fact]
    public async Task RepeatedStartDuringStartupCreatesOnlyOneInstance()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Ready = ready.Task;
        var first = controller.StartAsync(configuration, default);
        var second = controller.StartAsync(configuration, default);
        Assert.False(second.IsCompleted);
        ready.SetResult();
        await Task.WhenAll(first, second);
        Assert.Single(factory.Servers);
        await controller.StopAsync(default);
    }

    [Fact]
    public async Task FailedRegistrationReleasesTheServer()
    {
        scheduler.FailRegistration = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.StartAsync(configuration, default));
        Assert.True(Assert.Single(factory.Servers).Disposed);
        Assert.Equal(OpcUaServerState.Faulted, controller.Status.State);
    }

    private sealed class Factory : IOpcUaServerFactory
    {
        public List<Server> Servers { get; } = [];
        public Task Ready { get; set; } = Task.CompletedTask;

        public async Task<IOpcUaServerInstance> StartAsync(OpcUaServerConfiguration configuration,
            IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken)
        {
            await Ready.WaitAsync(cancellationToken);
            var server = new Server();
            Servers.Add(server);
            return server;
        }
    }

    private sealed class Server : IOpcUaServerInstance
    {
        public int Calls;
        public bool Disposed { get; private set; }

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            Interlocked.Increment(ref Calls);
            throw new InvalidOperationException("Ошибка публикации");
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Scheduler : ISignalScheduler, IAsyncDisposable
    {
        public ISampleBatchSink Destination { get; private set; } = null!;
        public Task Drain { get; set; } = Task.CompletedTask;
        public bool FailRegistration { get; set; }

        public Task<IAsyncDisposable> RegisterAsync(IReadOnlyList<SignalDefinition> signals,
            ISampleBatchSink destination, CancellationToken cancellationToken)
        {
            if (FailRegistration)
                throw new InvalidOperationException("Ошибка регистрации");
            Destination = destination;
            return Task.FromResult<IAsyncDisposable>(this);
        }

        public ValueTask DisposeAsync() => new(Drain);
    }
}
