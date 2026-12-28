namespace OpcUa.Bench.Host.Signals.Sources;

public sealed record ConstantSourceDefinition(double Value) : SignalSourceDefinition
{
    public override SignalDataType DataType => SignalDataType.Double;
}
