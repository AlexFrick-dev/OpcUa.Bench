namespace OpcUa.Bench.Host.Signals;

public sealed class WaveformChangeSet : IWaveformChangeSet
{
    public WaveformChangeSet(IReadOnlyList<SignalWaveform> waveforms)
    {
        throw new NotImplementedException();
    }

    public IReadOnlyList<Guid> SignalIds => throw new NotImplementedException();

    public IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds) =>
        throw new NotImplementedException();
}
