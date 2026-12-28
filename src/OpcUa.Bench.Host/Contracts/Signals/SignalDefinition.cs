using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalDefinition
{
    public partial Guid Id { get; }
    public partial SignalName Name { get; }
    public partial SignalGrid Grid { get; }
    public partial TimeSpan SubmitInterval { get; }
    public partial SignalSourceDefinition Source { get; }
    public partial SignalDataType DataType { get; }

    public partial SignalDefinition(Guid id, SignalName name, SignalGrid grid, TimeSpan submitInterval,
        SignalSourceDefinition source);
}
