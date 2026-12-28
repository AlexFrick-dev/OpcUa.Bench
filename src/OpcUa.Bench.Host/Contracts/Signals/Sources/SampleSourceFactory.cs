namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial class SampleSourceFactory : ISampleSourceFactory
{
    public partial ISampleSource Create(SignalDefinition signal);
    public partial ISampleSource Create(SignalWaveform waveform);

    private sealed partial class Direct : ISampleSource
    {
        public partial Direct(ManualSourceDefinition source);
        public partial SignalValue GetValue(long sampleIndex);
    }

    private sealed partial class Previous : ISampleSource
    {
        public partial Previous(ManualSourceDefinition source, SignalGrid grid);
        public partial SignalValue GetValue(long sampleIndex);
    }

    private sealed partial class Linear : ISampleSource
    {
        public partial Linear(ManualSourceDefinition source, SignalGrid grid);
        public partial SignalValue GetValue(long sampleIndex);
    }

    private sealed partial class Constant : ISampleSource
    {
        public partial Constant(SignalValue value);
        public partial SignalValue GetValue(long sampleIndex);
    }

    private sealed partial class Sine : ISampleSource
    {
        public partial Sine(SineSourceDefinition source, long count);
        public partial SignalValue GetValue(long sampleIndex);
    }

    private sealed partial class Saw : ISampleSource
    {
        public partial Saw(SawSourceDefinition source, long count);
        public partial SignalValue GetValue(long sampleIndex);
    }
}
