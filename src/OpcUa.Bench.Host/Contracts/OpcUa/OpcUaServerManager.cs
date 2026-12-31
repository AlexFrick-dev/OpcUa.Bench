using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Управляет жизненным циклом экземпляров OPC UA-серверов в пределах одного хоста.</summary>
/// <remarks>
/// При запуске передаёт фабрике арендованный снимок конфигурации, затем подключает получателя
/// отсчётов сервера к планировщику по идентификаторам сигналов из результата запуска.
/// </remarks>
public sealed class OpcUaServerManager : IOpcUaServerManager, IOpcUaServerFaultHandler, IAsyncDisposable
{
    public OpcUaServerManager(
        IOpcUaServerCatalog serverCatalog,
        IOpcUaServerFactory factory,
        ISignalScheduler scheduler,
        ServerFaultChannel faults,
        TimeProvider timeProvider)
        => throw new NotImplementedException();

    public Task<OpcUaServerStatus> StartAsync(Guid serverId, CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public Task<OpcUaServerStatus> StopAsync(Guid serverId, CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public Task<OpcUaServerStatus> RestartAsync(Guid serverId, CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public IReadOnlyList<OpcUaServerStatus> GetStatuses()
        => throw new NotImplementedException();

    public OpcUaServerStatus? GetStatus(Guid serverId)
        => throw new NotImplementedException();

    public Task HandleFaultAsync(ServerFault fault, CancellationToken cancellationToken)
        => throw new NotImplementedException();

    public ValueTask DisposeAsync()
        => throw new NotImplementedException();
}
