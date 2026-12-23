using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Signals;

public sealed record SignalDefinition
{
    public Guid Id { get; }
    public SignalName Name { get; }
    public SignalGrid Grid { get; }
    public TimeSpan SubmitInterval { get; }
    public SignalSourceDefinition Source { get; }
    public SignalDataType DataType => Source.DataType;

    internal SignalWaveform ToWaveform() => new(Id, Grid, Source, SubmitInterval);

    public SignalDefinition(Guid id, SignalName name, SignalGrid grid, TimeSpan submitInterval,
        SignalSourceDefinition source)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(submitInterval, TimeSpan.Zero);
        if (source is ManualSourceDefinition manual &&
            (grid.Period.Ticks % manual.PointStep.Ticks != 0 ||
             grid.Period.Ticks / manual.PointStep.Ticks != manual.Points.Length))
            throw new ArgumentException("Опорные точки должны покрывать ровно один период.", nameof(source));

        Id = id;
        Name = name;
        Grid = grid;
        SubmitInterval = submitInterval;
        Source = source;
    }
}
