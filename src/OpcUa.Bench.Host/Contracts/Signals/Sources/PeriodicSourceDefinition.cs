namespace OpcUa.Bench.Host.Signals.Sources;

public abstract partial record PeriodicSourceDefinition : SignalSourceDefinition
{
    public override SignalDataType DataType => SignalDataType.Double;
    public partial double Amplitude { get; }
    public partial double Offset { get; }
    public partial int Cycles { get; }
}
