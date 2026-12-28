using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalWaveform(
    Guid SignalId,
    SignalGrid Grid,
    SignalSourceDefinition Source,
    TimeSpan SubmitInterval)
{
    public partial SignalDataType DataType { get; }
}
