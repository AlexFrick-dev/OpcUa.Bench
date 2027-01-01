using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

internal static class ManagerTestSetup
{
    internal static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    internal static OpcUaServerManager CreateManager(
        IOpcUaServerCatalog? catalog = null,
        IOpcUaServerFactory? factory = null,
        ISignalScheduler? scheduler = null) =>
        new(catalog ?? new OpcUaServerCatalogStub(), factory ?? new OpcUaServerFactoryStub(),
            scheduler ?? new SignalSchedulerStub(), new ServerFaultChannel(), TimeProvider.System);


    internal static OpcUaServerConfiguration CreateConfiguration() =>
        new(Guid.NewGuid(), 4840, 1000, 128, new SignalSelection([], []));

    internal sealed class OpcUaServerConfigurationLeaseStub(OpcUaServerConfiguration configuration)
        : IOpcUaServerConfigurationLease
    {
        public OpcUaServerConfiguration Configuration => configuration;
        public void Dispose() { }
    }

    internal sealed class OpcUaServerInstanceStub(Func<ValueTask>? dispose = null, Action? submit = null)
        : IOpcUaServerInstance
    {
        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples) => submit?.Invoke();
        public ValueTask DisposeAsync() => dispose?.Invoke() ?? ValueTask.CompletedTask;
    }

    internal sealed class SignalSchedulerMock(List<(ISampleBatchSink Sink, Guid[] SignalIds)> calls)
        : ISignalScheduler
    {
        public Task SetSignalsAsync(ISampleBatchSink sink, IReadOnlyList<Guid> signalIds,
            CancellationToken cancellationToken)
        {
            lock (calls)
                calls.Add((sink, signalIds.ToArray()));
            return Task.CompletedTask;
        }
    }


    internal static TaskCompletionSource CreateSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal static async Task<(OpcUaServerManager Manager, Guid ServerId)> StartServerAsync(
        IOpcUaServerInstance server,
        ISignalScheduler? scheduler = null,
        IOpcUaServerConfigurationLease? lease = null)
    {
        var configuration = lease?.Configuration ?? CreateConfiguration();
        var leaseStub = lease ?? new OpcUaServerConfigurationLeaseStub(configuration);
        var manager = CreateManager(
            new OpcUaServerCatalogStub(_ => leaseStub),
            new OpcUaServerFactoryStub((_, _) =>
                Task.FromResult(new OpcUaServerStartResult(server, [Guid.NewGuid()]))),
            scheduler ?? new SignalSchedulerStub((_, _, _) => Task.CompletedTask));
        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);
        return (manager, configuration.Id);
    }


    internal sealed class OpcUaServerConfigurationLeaseMock(
        OpcUaServerConfiguration configuration, Action? release = null) : IOpcUaServerConfigurationLease
    {
        private readonly TaskCompletionSource released = CreateSignal();

        public OpcUaServerConfiguration Configuration => configuration;
        internal Task Released => released.Task;

        public void Dispose()
        {
            release?.Invoke();
            released.TrySetResult();
        }
    }


    internal static async Task<OpcUaServerStatus> WaitForStateAsync(
        IOpcUaServerManager manager, Guid serverId, OpcUaServerState state)
    {
        using var timeout = new CancellationTokenSource(TestTimeout);
        while (true)
        {
            var status = manager.GetStatus(serverId);
            if (status?.State == state)
                return status;

            await Task.Delay(TimeSpan.FromMilliseconds(10), timeout.Token);
        }
    }

    internal sealed class OpcUaServerCatalogMock(
        Func<Guid, IOpcUaServerConfigurationLease> acquire) : IOpcUaServerCatalog
    {
        public Task<IOpcUaServerConfigurationLease> AcquireAsync(Guid serverId, CancellationToken cancellationToken) =>
            Task.FromResult(acquire(serverId));
    }

    internal sealed class OpcUaServerFactoryMock(
        Func<OpcUaServerConfiguration, OpcUaServerStartResult> start) : IOpcUaServerFactory
    {
        public Task<OpcUaServerStartResult> StartAsync(
            OpcUaServerConfiguration configuration, CancellationToken cancellationToken) =>
            Task.FromResult(start(configuration));
    }

    internal sealed class OpcUaServerInstanceMock : IOpcUaServerInstance
    {
        internal List<(Guid SignalId, SignalSample[] Samples)> Submissions { get; } = [];

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples) =>
            Submissions.Add((signalId, samples.ToArray()));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    internal sealed class OpcUaServerCatalogStub(
        Func<Guid, IOpcUaServerConfigurationLease>? acquire = null) : IOpcUaServerCatalog
    {
        public Task<IOpcUaServerConfigurationLease> AcquireAsync(Guid serverId, CancellationToken cancellationToken) =>
            Task.FromResult(acquire?.Invoke(serverId) ?? throw new InvalidOperationException("Unexpected lease request."));
    }

    internal sealed class OpcUaServerFactoryStub(
        Func<OpcUaServerConfiguration, CancellationToken, Task<OpcUaServerStartResult>>? start = null)
        : IOpcUaServerFactory
    {
        public Task<OpcUaServerStartResult> StartAsync(
            OpcUaServerConfiguration configuration, CancellationToken cancellationToken) =>
            start?.Invoke(configuration, cancellationToken) ?? throw new InvalidOperationException("Unexpected start.");
    }

    internal sealed class SignalSchedulerStub(
        Func<ISampleBatchSink, IReadOnlyList<Guid>, CancellationToken, Task>? setSignals = null) : ISignalScheduler
    {
        public Task SetSignalsAsync(ISampleBatchSink sink, IReadOnlyList<Guid> signalIds,
            CancellationToken cancellationToken) => setSignals?.Invoke(sink, signalIds, cancellationToken)
                ?? throw new InvalidOperationException("Unexpected publication change.");
    }
}
