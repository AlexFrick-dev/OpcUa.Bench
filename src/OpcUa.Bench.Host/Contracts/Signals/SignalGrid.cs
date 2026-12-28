namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalGrid
{
    public partial TimeSpan Period { get; }
    public partial TimeSpan SampleStep { get; }
    public partial long SampleCount { get; }

    public partial SignalGrid(TimeSpan period, TimeSpan sampleStep);
}
