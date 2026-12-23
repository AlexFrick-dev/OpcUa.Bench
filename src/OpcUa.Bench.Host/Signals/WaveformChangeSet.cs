using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals;

public sealed class WaveformChangeSet : IWaveformChangeSet
{
    private readonly ImmutableArray<SignalWaveform> waveforms;

    public WaveformChangeSet(IReadOnlyList<SignalWaveform> waveforms)
    {
        this.waveforms = waveforms.ToImmutableArray();
        SignalIds = this.waveforms.Select(waveform => waveform.SignalId).ToImmutableArray();
    }

    public IReadOnlyList<Guid> SignalIds { get; }

    public IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds)
    {
        var requestedIds = signalIds.ToHashSet();
        return waveforms.Where(waveform => requestedIds.Contains(waveform.SignalId)).ToImmutableArray();
    }
}
