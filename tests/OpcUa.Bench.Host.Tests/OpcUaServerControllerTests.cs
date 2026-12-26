using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// Проверяет управление экземпляром OPC UA-сервера при запуске, остановке и удалении.
///
/// Контроллер назначает планировщику выбранные сигналы после готовности сервера и дожидается
/// завершения передач перед освобождением нод. Ошибки и устаревшие faults не останавливают другой экземпляр.
/// </summary>
public sealed class OpcUaServerControllerTests : IAsyncLifetime
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");
    private readonly SqliteConfigurationStore store;
    private readonly SignalDefinition signal = new(Guid.NewGuid(), SignalName.Parse("Ток"),
        new SignalGrid(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10)),
        TimeSpan.FromMilliseconds(50), new ConstantSourceDefinition(1));
    private readonly OpcUaServerConfiguration configuration;
    private readonly ServerFaultChannel faults = new();
    private readonly Factory factory = new();
    private readonly SignalSchedulerMock schedulerMock = new();
    private readonly OpcUaServerController controller;

    public OpcUaServerControllerTests()
    {
        store = new SqliteConfigurationStore(Path.Combine(directory.FullName, "test.db"));
        store.Initialize();
        configuration = new(Guid.NewGuid(), 4840, 100, 100, new([signal.Id], []));
        controller = new OpcUaServerController(configuration.Id, new SignalCatalog(store), factory,
            schedulerMock, faults, TimeProvider.System);
    }

    public Task InitializeAsync() => store.SaveSignalAsync(signal, default);

    public Task DisposeAsync()
    {
        directory.Delete(recursive: true);
        return Task.CompletedTask;
    }

    // Проверяет, что ошибка публикации останавливает сервер только после отключения sink.
    [Fact]
    public async Task PublicationFaultIsReportedOnceAndStopsOnlyAfterSinkRemoval()
    {
        await controller.StartAsync(configuration, default);
        var server = Assert.Single(factory.Servers);
        var assignment = Assert.Single(schedulerMock.SetSignalsCalls);
        Assert.Equal([signal.Id], assignment.SignalIds);
        var sink = assignment.Sink;
        Parallel.For(0, 32, _ => sink.Submit(Guid.NewGuid(), [default]));
        var calls = server.Calls;
        sink.Submit(Guid.NewGuid(), [default]);
        Assert.Equal(calls, server.Calls);
        Assert.True(faults.Reader.TryRead(out var fault));
        Assert.False(faults.Reader.TryRead(out _));
        Assert.Equal(controller.Status.InstanceId, fault.InstanceId);
        Assert.False(server.Disposed);

        var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        schedulerMock.Drain = drained.Task;
        var handling = controller.HandleFaultAsync(fault, default);
        Assert.Equal(OpcUaServerState.Stopping, controller.Status.State);
        Assert.False(server.Disposed);
        var removal = schedulerMock.SetSignalsCalls[^1];
        Assert.Same(sink, removal.Sink);
        Assert.Empty(removal.SignalIds);
        drained.SetResult();
        await handling;
        Assert.True(server.Disposed);
        Assert.Equal(OpcUaServerState.Faulted, controller.Status.State);
        Assert.Equal(fault.Error.Message, controller.Status.Error);
    }

    // Проверяет, что fault старого экземпляра не останавливает новый экземпляр.
    [Fact]
    public async Task DelayedFaultCannotStopNewInstance()
    {
        await controller.StartAsync(configuration, default);
        var oldSink = Assert.Single(schedulerMock.SetSignalsCalls).Sink;
        oldSink.Submit(Guid.NewGuid(), [default]);
        Assert.True(faults.Reader.TryRead(out var oldFault));
        await controller.StopAsync(default);
        await controller.StartAsync(configuration, default);
        await controller.HandleFaultAsync(oldFault, default);

        Assert.NotEqual(oldFault.InstanceId, controller.Status.InstanceId);
        Assert.Equal(OpcUaServerState.Running, controller.Status.State);
        Assert.False(factory.Servers[1].Disposed);
        var newSink = schedulerMock.SetSignalsCalls[^1].Sink;
        newSink.Submit(Guid.NewGuid(), [default]);
        Assert.True(faults.Reader.TryRead(out var newFault));
        Assert.Equal(controller.Status.InstanceId, newFault.InstanceId);
        await controller.HandleFaultAsync(newFault, default);
        Assert.True(factory.Servers[1].Disposed);
    }

    // Проверяет, что удаление ждёт запуска, отключает sink и запрещает последующий перезапуск.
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
        Assert.Empty(schedulerMock.SetSignalsCalls);
        ready.SetResult();
        await Task.WhenAll(start, deletion);

        Assert.True(Assert.Single(factory.Servers).Disposed);
        Assert.Collection(schedulerMock.SetSignalsCalls,
            call => Assert.Equal([signal.Id], call.SignalIds),
            call => Assert.Empty(call.SignalIds));
        Assert.Empty(await store.LoadServersAsync(default));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => controller.StartAsync(configuration, default));
    }

    // Проверяет, что повторный запуск во время старта создаёт и назначает только один экземпляр.
    [Fact]
    public async Task RepeatedStartDuringStartupCreatesOnlyOneInstance()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Ready = ready.Task;
        var first = controller.StartAsync(configuration, default);
        var second = controller.StartAsync(configuration, default);
        Assert.False(second.IsCompleted);
        Assert.Empty(schedulerMock.SetSignalsCalls);
        ready.SetResult();
        await Task.WhenAll(first, second);
        Assert.Single(factory.Servers);
        var assignment = Assert.Single(schedulerMock.SetSignalsCalls);
        Assert.Equal([signal.Id], assignment.SignalIds);
        await controller.StopAsync(default);
        Assert.Empty(schedulerMock.SetSignalsCalls[^1].SignalIds);
    }

    // Проверяет, что отказ планировщика освобождает уже запущенный сервер.
    [Fact]
    public async Task FailedAssignmentReleasesTheServer()
    {
        schedulerMock.FailAssignment = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.StartAsync(configuration, default));
        Assert.True(Assert.Single(factory.Servers).Disposed);
        Assert.Equal(OpcUaServerState.Faulted, controller.Status.State);
        Assert.Equal([signal.Id], Assert.Single(schedulerMock.SetSignalsCalls).SignalIds);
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

    private sealed class SignalSchedulerMock : ISignalScheduler
    {
        public ISampleBatchSink Destination { get; private set; } = null!;
        public Task Drain { get; set; } = Task.CompletedTask;
        public bool FailAssignment { get; set; }
        public List<(ISampleBatchSink Sink, Guid[] SignalIds)> SetSignalsCalls { get; } = [];

        public Task SetSignalsAsync(
            ISampleBatchSink sink, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            SetSignalsCore(sink, signalIds);

        public Task ApplyAsync(IReadOnlyList<SignalPublication> publications, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        private Task SetSignalsCore(ISampleBatchSink sink, IReadOnlyList<Guid> signalIds)
        {
            var call = (sink, signalIds.ToArray());
            SetSignalsCalls.Add(call);
            if (signalIds.Count == 0)
                return Drain;

            if (FailAssignment)
                throw new InvalidOperationException("Ошибка назначения сигналов.");

            Destination = sink;
            return Task.CompletedTask;
        }
    }
}
