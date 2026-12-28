namespace OpcUa.Bench.Host.Signals;

public sealed partial class WaveformChangeSet : IWaveformChangeSet
{
    public partial WaveformChangeSet(IReadOnlyList<SignalWaveform> waveforms);
    public partial IReadOnlyList<Guid> SignalIds { get; }
    public partial IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds);
}
