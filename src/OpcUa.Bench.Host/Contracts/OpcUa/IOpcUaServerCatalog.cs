namespace OpcUa.Bench.Host.OpcUa;

public interface IOpcUaServerCatalog
{
    Task<IOpcUaServerConfigurationLease> AcquireAsync(Guid serverId, CancellationToken cancellationToken);
}
