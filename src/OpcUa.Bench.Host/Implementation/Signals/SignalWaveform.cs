using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalWaveform
{
    public partial SignalDataType DataType => Source.DataType;
}
