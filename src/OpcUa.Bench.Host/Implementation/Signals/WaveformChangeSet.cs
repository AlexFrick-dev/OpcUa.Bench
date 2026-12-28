using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals;

public sealed partial class WaveformChangeSet : IWaveformChangeSet
{
    private readonly ImmutableArray<SignalWaveform> waveforms;
    private readonly ImmutableArray<Guid> signalIds;

    public partial WaveformChangeSet(IReadOnlyList<SignalWaveform> waveforms)
    {
        this.waveforms = waveforms.ToImmutableArray();
        signalIds = this.waveforms.Select(waveform => waveform.SignalId).ToImmutableArray();
    }

    public partial IReadOnlyList<Guid> SignalIds { get => signalIds; }

    public partial IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds)
    {
        var requestedIds = signalIds.ToHashSet();
        return waveforms.Where(waveform => requestedIds.Contains(waveform.SignalId)).ToImmutableArray();
    }
}
