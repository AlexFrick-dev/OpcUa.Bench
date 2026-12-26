using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>
/// Один контроллер на конфигурацию, в том числе между перезапусками.
/// Менеджер передаёт сюда токен остановки хоста, независимый от HTTP-запроса.
/// </summary>
public sealed class OpcUaServerController
{
    private readonly Guid serverId;
    private readonly ISignalCatalog catalog;
    private readonly IOpcUaServerFactory factory;
    private readonly ServerPublications? publications;
    private readonly ISignalScheduler? scheduler;
    private readonly ServerFaultChannel faults;
    private readonly TimeProvider timeProvider;
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile OpcUaServerStatus status;
    private IOpcUaServerInstance? server;
    private ISampleBatchSink? activeSink;
    private bool deleted;

    public OpcUaServerController(Guid serverId, ISignalCatalog catalog, IOpcUaServerFactory factory,
        ServerPublications publications, ServerFaultChannel faults, TimeProvider timeProvider)
    {
        this.serverId = serverId;
        this.catalog = catalog;
        this.factory = factory;
        this.publications = publications;
        this.faults = faults;
        this.timeProvider = timeProvider;
        status = new(serverId, OpcUaServerState.Stopped, null, null);
    }

    public OpcUaServerController(Guid serverId, ISignalCatalog catalog, IOpcUaServerFactory factory,
        ISignalScheduler scheduler, ServerFaultChannel faults, TimeProvider timeProvider)
    {
        this.serverId = serverId;
        this.catalog = catalog;
        this.factory = factory;
        this.scheduler = scheduler;
        this.faults = faults;
        this.timeProvider = timeProvider;
        status = new(serverId, OpcUaServerState.Stopped, null, null);
    }

    public OpcUaServerStatus Status => status;

    public async Task StartAsync(OpcUaServerConfiguration configuration, CancellationToken stoppingToken)
    {
        if (configuration.Id != serverId)
            throw new ArgumentException("Конфигурация относится к другому серверу.", nameof(configuration));

        await gate.WaitAsync(stoppingToken);
        try
        {
            ObjectDisposedException.ThrowIf(deleted, this);
            if (status.State == OpcUaServerState.Running)
                return;

            // Если предыдущая остановка не удалась, сначала завершаем освобождение ресурсов.
            if (server is not null)
                await StopCoreAsync();

            var instanceId = Guid.NewGuid();
            status = new(serverId, OpcUaServerState.Starting, null, null) { InstanceId = instanceId };
            try
            {
                var signals = await catalog.ResolveAsync(configuration.Selection, stoppingToken);
                server = await factory.StartAsync(configuration, signals, stoppingToken);
                var sink = faults.Observe(serverId, instanceId, server);
                await SetSignalsAsync(sink, signals, stoppingToken);
                activeSink = sink;
                status = status with { State = OpcUaServerState.Running, StartedAt = timeProvider.GetUtcNow() };
            }
            catch (Exception error)
            {
                await StopCoreAsync(error);
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await StopCoreAsync();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task HandleFaultAsync(ServerFault fault, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (fault.ServerId == serverId && fault.InstanceId == status.InstanceId &&
                status.State == OpcUaServerState.Running)
                await StopCoreAsync(fault.Error);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task DeleteAsync(IConfigurationStore store, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (deleted)
                return;

            await StopCoreAsync();
            await store.DeleteServerAsync(serverId, cancellationToken);
            deleted = true;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task StopCoreAsync(Exception? fault = null)
    {
        status = status with { State = OpcUaServerState.Stopping };
        try
        {
            // Сначала дожидаемся возврата из всех текущих Submit, затем освобождаем ноды.
            if (activeSink is not null)
            {
                await SetSignalsAsync(activeSink, [], CancellationToken.None);
                activeSink = null;
            }
            if (server is not null)
            {
                await server.DisposeAsync();
                server = null;
            }
        }
        catch (Exception error)
        {
            status = status with { State = OpcUaServerState.Faulted, Error = error.Message };
            throw;
        }

        status = fault is null
            ? new(serverId, OpcUaServerState.Stopped, null, null)
            : status with { State = OpcUaServerState.Faulted, Error = fault.Message };
    }

    private Task SetSignalsAsync(ISampleBatchSink sink, IReadOnlyList<SignalDefinition> signals,
        CancellationToken cancellationToken)
    {
        if (publications is not null)
            return publications.SetSignalsAsync(sink, signals, cancellationToken);

        if (scheduler is not null)
            return scheduler.SetSignalsAsync(sink, signals.Select(signal => signal.Id).ToArray(), cancellationToken);

        throw new InvalidOperationException("Не задан способ управления публикациями сервера.");
    }
}
