namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial record ConstantSourceDefinition
{
    public override partial SignalDataType DataType => SignalDataType.Double;
}
