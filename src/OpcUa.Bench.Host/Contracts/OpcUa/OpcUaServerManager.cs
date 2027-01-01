using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Управляет жизненным циклом экземпляров OPC UA-серверов в пределах одного хоста.</summary>
/// <remarks>
/// При запуске передаёт фабрике арендованный снимок конфигурации, затем подключает получателя
/// отсчётов сервера к планировщику по идентификаторам сигналов из результата запуска.
/// </remarks>
public sealed partial class OpcUaServerManager : IOpcUaServerManager, IOpcUaServerFaultHandler, IAsyncDisposable
{
    public partial OpcUaServerManager(
        IOpcUaServerCatalog serverCatalog,
        IOpcUaServerFactory factory,
        ISignalScheduler scheduler,
        ServerFaultChannel faults,
        TimeProvider timeProvider);

    public partial Task<OpcUaServerStatus> StartAsync(Guid serverId, CancellationToken cancellationToken);
    public partial Task<OpcUaServerStatus> StopAsync(Guid serverId, CancellationToken cancellationToken);
    public partial Task<OpcUaServerStatus> RestartAsync(Guid serverId, CancellationToken cancellationToken);
    public partial IReadOnlyList<OpcUaServerStatus> GetStatuses();
    public partial OpcUaServerStatus? GetStatus(Guid serverId);
    public partial Task HandleFaultAsync(ServerFault fault, CancellationToken cancellationToken);
    public partial ValueTask DisposeAsync();
}
