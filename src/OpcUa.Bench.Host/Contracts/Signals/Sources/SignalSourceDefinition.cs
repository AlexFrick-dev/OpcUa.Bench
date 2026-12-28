namespace OpcUa.Bench.Host.Signals.Sources;

public abstract record SignalSourceDefinition
{
    public abstract SignalDataType DataType { get; }
}
