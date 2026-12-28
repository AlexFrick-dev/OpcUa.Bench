namespace OpcUa.Bench.Host.Signals.Sources;

public abstract partial record PeriodicSourceDefinition : SignalSourceDefinition
{
    public override partial SignalDataType DataType { get; }
    public partial double Amplitude { get; }
    public partial double Offset { get; }
    public partial int Cycles { get; }
}
