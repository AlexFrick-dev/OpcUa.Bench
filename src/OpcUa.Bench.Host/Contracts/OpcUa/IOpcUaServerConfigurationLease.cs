namespace OpcUa.Bench.Host.OpcUa;

/// <summary>An exclusive lease on an OPC UA server configuration.</summary>
/// <remarks>
/// Hold the lease through server cleanup, including after a failed start.
/// <see cref="IDisposable.Dispose"/> releases the lease and allows deletion.
/// </remarks>
public interface IOpcUaServerConfigurationLease : IDisposable
{
    /// <summary>The configuration at acquisition time. Later changes apply on the next start.</summary>
    OpcUaServerConfiguration Configuration { get; }
}
