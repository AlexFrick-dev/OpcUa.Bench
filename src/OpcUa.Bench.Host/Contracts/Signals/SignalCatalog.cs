using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Signals;

public sealed partial class SignalCatalog : ISignalCatalog
{
    public partial event Action<IWaveformChangeSet>? WaveformsChanged;

    public partial SignalCatalog(IConfigurationStore store);

    public partial Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken);

    public partial Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
        IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken);

    public partial Task<IReadOnlyList<SignalDefinition>> ResolveAsync(
        SignalSelection selection, CancellationToken cancellationToken);

    public partial Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken);
    public partial Task SaveAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken);

    public partial Task DeleteAsync(Guid signalId, CancellationToken cancellationToken);
}
