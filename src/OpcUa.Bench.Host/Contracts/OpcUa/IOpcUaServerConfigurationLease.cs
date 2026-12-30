namespace OpcUa.Bench.Host.OpcUa;

public interface IOpcUaServerConfigurationLease : IDisposable
{
    OpcUaServerConfiguration Configuration { get; }
}
