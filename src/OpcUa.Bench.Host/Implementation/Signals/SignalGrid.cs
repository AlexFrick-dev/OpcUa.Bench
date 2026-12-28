namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalGrid
{
    private readonly TimeSpan period;
    private readonly TimeSpan sampleStep;

    public partial TimeSpan Period { get => period; }
    public partial TimeSpan SampleStep { get => sampleStep; }
    public partial long SampleCount => Period.Ticks / SampleStep.Ticks;

    public partial SignalGrid(TimeSpan period, TimeSpan sampleStep)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(period, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleStep, TimeSpan.Zero);
        if (period.Ticks % sampleStep.Ticks != 0)
            throw new ArgumentException("Период должен быть кратен шагу отсчётов.", nameof(period));

        this.period = period;
        this.sampleStep = sampleStep;
    }
}
