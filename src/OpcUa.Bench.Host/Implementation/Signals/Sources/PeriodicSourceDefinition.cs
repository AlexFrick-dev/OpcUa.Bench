namespace OpcUa.Bench.Host.Signals.Sources;

public abstract partial record PeriodicSourceDefinition
{
    private readonly double amplitude;
    private readonly double offset;
    private readonly int cycles;

    public override partial SignalDataType DataType => SignalDataType.Double;
    public partial double Amplitude { get => amplitude; }
    public partial double Offset { get => offset; }
    public partial int Cycles { get => cycles; }

    protected PeriodicSourceDefinition(double amplitude, double offset, int cycles)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cycles, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cycles, 8);
        this.amplitude = amplitude;
        this.offset = offset;
        this.cycles = cycles;
    }
}
