namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial record ConstantSourceDefinition(double Value) : SignalSourceDefinition
{
    public override partial SignalDataType DataType { get; }
}
