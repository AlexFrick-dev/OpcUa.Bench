namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Tracks OPC UA server configuration leases in one catalog per host.</summary>
public interface IOpcUaServerCatalog
{
    /// <summary>Acquires an exclusive lease on a saved configuration and returns its snapshot with the lease.</summary>
    /// <remarks>
    /// Acquisition is atomic with respect to deletion and fails if the configuration is missing or already leased.
    /// An active lease blocks deletion. Reads and updates remain available without a lease.
    /// </remarks>
    Task<IOpcUaServerConfigurationLease> AcquireAsync(Guid serverId, CancellationToken cancellationToken);
}
