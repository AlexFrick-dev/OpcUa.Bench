namespace OpcUa.Bench.Host.Signals.Sources;

public sealed record SineSourceDefinition(double Amplitude, double Offset, int Cycles = 1)
    : PeriodicSourceDefinition(Amplitude, Offset, Cycles);
