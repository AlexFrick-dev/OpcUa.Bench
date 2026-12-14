namespace OpcUa.Bench.Host.Signals.Sources;

public abstract record SignalSourceDefinition
{
    public abstract SignalDataType DataType { get; }
}

public sealed record ConstantSourceDefinition(double Value) : SignalSourceDefinition
{
    public override SignalDataType DataType => SignalDataType.Double;
}

public abstract record PeriodicSourceDefinition : SignalSourceDefinition
{
    public override SignalDataType DataType => SignalDataType.Double;
    public double Amplitude { get; }
    public double Offset { get; }
    public int Cycles { get; }

    protected PeriodicSourceDefinition(double amplitude, double offset, int cycles)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cycles, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cycles, 8);
        Amplitude = amplitude;
        Offset = offset;
        Cycles = cycles;
    }
}

public sealed record SineSourceDefinition(double Amplitude, double Offset, int Cycles = 1)
    : PeriodicSourceDefinition(Amplitude, Offset, Cycles);

public sealed record SawSourceDefinition(double Amplitude, double Offset, int Cycles = 1, bool Descending = false)
    : PeriodicSourceDefinition(Amplitude, Offset, Cycles);
