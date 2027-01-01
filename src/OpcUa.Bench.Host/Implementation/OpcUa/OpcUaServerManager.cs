using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

public sealed partial class OpcUaServerManager
{
    private readonly IOpcUaServerCatalog serverCatalog;
    private readonly IOpcUaServerFactory factory;
    private readonly ISignalScheduler scheduler;
    private readonly ServerFaultChannel faults;
    private readonly TimeProvider timeProvider;
    private readonly object gate = new();
    private readonly Dictionary<Guid, ServerEntry> servers = [];
    private Task? disposal;

    public partial OpcUaServerManager(
        IOpcUaServerCatalog serverCatalog,
        IOpcUaServerFactory factory,
        ISignalScheduler scheduler,
        ServerFaultChannel faults,
        TimeProvider timeProvider)
    {
        this.serverCatalog = serverCatalog;
        this.factory = factory;
        this.scheduler = scheduler;
        this.faults = faults;
        this.timeProvider = timeProvider;
    }

    public partial Task<OpcUaServerStatus> StartAsync(Guid serverId, CancellationToken cancellationToken) =>
        Enqueue(serverId, StartCoreAsync, cancellationToken);

    public partial Task<OpcUaServerStatus> StopAsync(Guid serverId, CancellationToken cancellationToken) =>
        Enqueue(serverId, entry => StopCoreAsync(entry), cancellationToken);

    public partial Task<OpcUaServerStatus> RestartAsync(Guid serverId, CancellationToken cancellationToken) =>
        Enqueue(serverId, async entry =>
        {
            await StopCoreAsync(entry).ConfigureAwait(false);
            return await StartCoreAsync(entry).ConfigureAwait(false);
        }, cancellationToken);

    public partial IReadOnlyList<OpcUaServerStatus> GetStatuses()
    {
        lock (gate)
            return servers.Values.Select(entry => entry.Status).OfType<OpcUaServerStatus>().ToArray();
    }

    public partial OpcUaServerStatus? GetStatus(Guid serverId)
    {
        lock (gate)
            return servers.GetValueOrDefault(serverId)?.Status;
    }

    public partial Task HandleFaultAsync(ServerFault fault, CancellationToken cancellationToken) =>
        Enqueue(fault.ServerId, async entry =>
        {
            var status = entry.Status;
            if (status?.State != OpcUaServerState.Running || status.InstanceId != fault.InstanceId)
                return status;

            return await StopCoreAsync(entry, fault.Error).ConfigureAwait(false);
        }, cancellationToken);

    public partial ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (disposal is null || disposal.IsFaulted)
            {
                disposal = Task.WhenAll(servers.Values.Select(entry =>
                    RunAfterAsync(entry.Tail, async () =>
                    {
                        if (entry.Lease is not null)
                            return await StopCoreAsync(entry).ConfigureAwait(false);

                        return entry.Status;
                    })));
            }

            return new ValueTask(disposal);
        }
    }

    private Task<TResult> Enqueue<TResult>(
        Guid serverId, Func<ServerEntry, Task<TResult>> command, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<TResult>(cancellationToken);

        Task<TResult> completion;
        lock (gate)
        {
            if (disposal is not null)
                return Task.FromException<TResult>(new ObjectDisposedException(nameof(OpcUaServerManager)));

            if (!servers.TryGetValue(serverId, out var entry))
            {
                entry = new ServerEntry(serverId);
                servers.Add(serverId, entry);
            }

            completion = RunAfterAsync(entry.Tail, () => command(entry));
            // Очередь продолжается после ошибок, даже если вызывающий код уже отменил ожидание.
            entry.Tail = ObserveCompletionAsync(completion);
        }

        return completion.WaitAsync(cancellationToken);
    }

    private static async Task<TResult> RunAfterAsync<TResult>(Task previous, Func<Task<TResult>> command)
    {
        // Внешние зависимости вызываются вне стека, в котором захвачен gate.
        await previous.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        return await command().ConfigureAwait(false);
    }

    private static async Task ObserveCompletionAsync(Task command) =>
        await command.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    private async Task<OpcUaServerStatus> StartCoreAsync(ServerEntry entry)
    {
        if (entry.Status is { State: OpcUaServerState.Running } running)
            return running;

        if (entry.Lease is not null)
            throw new InvalidOperationException("Сначала нужно завершить освобождение ресурсов сервера.");

        SetStatus(entry, OpcUaServerState.Starting);
        try
        {
            entry.Lease = await serverCatalog.AcquireAsync(entry.ServerId, CancellationToken.None).ConfigureAwait(false);
            var result = await factory.StartAsync(entry.Lease.Configuration, CancellationToken.None).ConfigureAwait(false);
            entry.Instance = result.Server;
            var instanceId = Guid.NewGuid();
            if (result.SignalIds.Count != 0)
            {
                var sink = faults.Observe(entry.ServerId, instanceId, result.Server);
                await scheduler.SetSignalsAsync(sink, result.SignalIds, CancellationToken.None).ConfigureAwait(false);
                entry.Sink = sink;
            }

            return SetStatus(entry, OpcUaServerState.Running, timeProvider.GetUtcNow(), instanceId);
        }
        catch (Exception error)
        {
            try
            {
                await ReleaseResourcesAsync(entry).ConfigureAwait(false);
            }
            catch (Exception cleanupError)
            {
                var combined = new AggregateException(error, cleanupError);
                SetStatus(entry, OpcUaServerState.Faulted, error: combined.Message);
                throw combined;
            }

            SetStatus(entry, OpcUaServerState.Faulted, error: error.Message);
            throw;
        }
    }

    private async Task<OpcUaServerStatus> StopCoreAsync(ServerEntry entry, Exception? fault = null)
    {
        var previous = entry.Status;
        if (entry.Lease is not null)
        {
            SetStatus(entry, OpcUaServerState.Stopping, previous?.StartedAt, previous?.InstanceId);
            try
            {
                await ReleaseResourcesAsync(entry).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                SetStatus(entry, OpcUaServerState.Faulted, previous?.StartedAt, previous?.InstanceId, error.Message);
                throw;
            }
        }

        return fault is null
            ? SetStatus(entry, OpcUaServerState.Stopped)
            : SetStatus(entry, OpcUaServerState.Faulted, previous?.StartedAt, previous?.InstanceId, fault.Message);
    }

    private async Task ReleaseResourcesAsync(ServerEntry entry)
    {
        if (entry.Sink is { } sink)
        {
            await scheduler.SetSignalsAsync(sink, [], CancellationToken.None).ConfigureAwait(false);
            entry.Sink = null;
        }

        if (entry.Instance is { } instance)
        {
            await instance.DisposeAsync().ConfigureAwait(false);
            entry.Instance = null;
        }

        entry.Lease?.Dispose();
        entry.Lease = null;
    }

    private OpcUaServerStatus SetStatus(ServerEntry entry, OpcUaServerState state,
        DateTimeOffset? startedAt = null, Guid? instanceId = null, string? error = null)
    {
        var status = new OpcUaServerStatus(entry.ServerId, state, startedAt, error) { InstanceId = instanceId };
        lock (gate)
            entry.Status = status;

        return status;
    }

    private sealed class ServerEntry(Guid serverId)
    {
        internal Guid ServerId { get; } = serverId;
        internal Task Tail { get; set; } = Task.CompletedTask;
        internal OpcUaServerStatus? Status { get; set; }
        internal IOpcUaServerConfigurationLease? Lease { get; set; }
        internal IOpcUaServerInstance? Instance { get; set; }
        internal ISampleBatchSink? Sink { get; set; }
    }
}
