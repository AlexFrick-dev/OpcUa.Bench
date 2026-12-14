using System.Collections.Immutable;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Signals;

public sealed class SignalCatalog(IConfigurationStore store) : ISignalCatalog
{
    public Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken) =>
        store.LoadSignalsAsync(cancellationToken);

    public async Task<IReadOnlyList<SignalDefinition>> ResolveAsync(
        SignalSelection selection, CancellationToken cancellationToken)
    {
        var signals = await GetAllAsync(cancellationToken);
        return signals.Where(selection.Includes).ToImmutableArray();
    }

    public Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
        store.SaveSignalAsync(signal, cancellationToken);

    public Task DeleteAsync(Guid signalId, CancellationToken cancellationToken) =>
        store.DeleteSignalAsync(signalId, cancellationToken);
}
