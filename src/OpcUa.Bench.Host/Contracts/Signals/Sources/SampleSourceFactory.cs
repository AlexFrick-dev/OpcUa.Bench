namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial class SampleSourceFactory : ISampleSourceFactory
{
    public partial ISampleSource Create(SignalDefinition signal);
    public partial ISampleSource Create(SignalWaveform waveform);
}
