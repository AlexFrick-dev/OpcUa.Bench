using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalDefinition
{
    private readonly Guid id;
    private readonly SignalName name;
    private readonly SignalGrid grid;
    private readonly TimeSpan submitInterval;
    private readonly SignalSourceDefinition source;

    public partial Guid Id { get => id; }
    public partial SignalName Name { get => name; }
    public partial SignalGrid Grid { get => grid; }
    public partial TimeSpan SubmitInterval { get => submitInterval; }
    public partial SignalSourceDefinition Source { get => source; }
    public partial SignalDataType DataType => Source.DataType;

    internal SignalWaveform ToWaveform() => new(Id, Grid, Source, SubmitInterval);

    public partial SignalDefinition(Guid id, SignalName name, SignalGrid grid, TimeSpan submitInterval,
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

        this.id = id;
        this.name = name;
        this.grid = grid;
        this.submitInterval = submitInterval;
        this.source = source;
    }
}
