namespace OpcUa.Bench.Host.Signals.Sources;

public interface ISampleSourceFactory
{
    ISampleSource Create(SignalDefinition signal);
}
