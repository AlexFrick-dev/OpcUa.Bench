namespace OpcUa.Bench.Host.Signals.Sources;

public sealed record SawSourceDefinition(double Amplitude, double Offset, int Cycles = 1, bool Descending = false)
    : PeriodicSourceDefinition(Amplitude, Offset, Cycles);
