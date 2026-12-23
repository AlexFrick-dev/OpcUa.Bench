using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Signals;

public sealed record SignalWaveform(
    Guid SignalId,
    SignalGrid Grid,
    SignalSourceDefinition Source,
    TimeSpan SubmitInterval)
{
    public SignalDataType DataType => Source.DataType;
}
