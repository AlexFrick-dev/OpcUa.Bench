namespace OpcUa.Bench.Host.Signals;

public sealed record SignalGrid
{
    public TimeSpan Period { get; }
    public TimeSpan SampleStep { get; }
    public long SampleCount => Period.Ticks / SampleStep.Ticks;

    public SignalGrid(TimeSpan period, TimeSpan sampleStep)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(period, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(sampleStep, TimeSpan.Zero);
        if (period.Ticks % sampleStep.Ticks != 0)
            throw new ArgumentException("Период должен быть кратен шагу отсчётов.", nameof(period));

        Period = period;
        SampleStep = sampleStep;
    }
}
