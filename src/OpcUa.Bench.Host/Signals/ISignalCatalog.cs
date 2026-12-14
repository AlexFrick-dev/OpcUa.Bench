namespace OpcUa.Bench.Host.Signals;

public interface ISignalCatalog
{
    Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Снимок состава публикации без повторов, по одному определению на группу тегов.</summary>
    Task<IReadOnlyList<SignalDefinition>> ResolveAsync(SignalSelection selection, CancellationToken cancellationToken);

    Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken);

    Task DeleteAsync(Guid signalId, CancellationToken cancellationToken);
}
