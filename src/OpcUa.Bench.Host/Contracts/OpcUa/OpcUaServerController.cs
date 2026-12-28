using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.OpcUa;

public sealed partial class OpcUaServerController
{
    public partial OpcUaServerController(Guid serverId, ISignalCatalog catalog, IOpcUaServerFactory factory,
        ISignalScheduler scheduler, ServerFaultChannel faults, TimeProvider timeProvider);

    public partial OpcUaServerStatus Status { get; }

    public partial Task StartAsync(OpcUaServerConfiguration configuration, CancellationToken stoppingToken);
    public partial Task StopAsync(CancellationToken cancellationToken);
    public partial Task HandleFaultAsync(ServerFault fault, CancellationToken cancellationToken);
    public partial Task DeleteAsync(IConfigurationStore store, CancellationToken cancellationToken);
}
