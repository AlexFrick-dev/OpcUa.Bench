namespace OpcUa.Bench.Host.Signals;

public interface IWaveformChangeSet
{
    IReadOnlyList<Guid> SignalIds { get; }

    IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds);
}
