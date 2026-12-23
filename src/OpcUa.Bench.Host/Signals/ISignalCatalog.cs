namespace OpcUa.Bench.Host.Signals;

public interface ISignalCatalog
{
    /// <summary>Передаёт снимок изменений формы после успешного сохранения.</summary>
    event Action<IWaveformChangeSet>? WaveformsChanged;

    Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Возвращает формы существующих сигналов с запрошенными идентификаторами.</summary>
    Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
        IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken);

    /// <summary>Снимок состава публикации без повторов, по одному определению на группу тегов.</summary>
    Task<IReadOnlyList<SignalDefinition>> ResolveAsync(SignalSelection selection, CancellationToken cancellationToken);

    Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken);
    Task SaveAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken);

    Task DeleteAsync(Guid signalId, CancellationToken cancellationToken);
}
