using System.Collections.Immutable;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Signals;

public sealed partial class SignalCatalog
{
    private readonly IConfigurationStore store;
    private readonly SemaphoreSlim writeGate = new(1, 1);

    private event Action<IWaveformChangeSet>? waveformsChanged;

    public partial event Action<IWaveformChangeSet>? WaveformsChanged
    {
        add => waveformsChanged += value;
        remove => waveformsChanged -= value;
    }

    public partial SignalCatalog(IConfigurationStore store)
    {
        this.store = store;
    }

    public partial Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken) =>
        store.LoadSignalsAsync(cancellationToken);

    public async partial Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
        IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken)
    {
        var ids = signalIds.ToHashSet();
        var signals = await GetAllAsync(cancellationToken);
        return signals.Where(signal => ids.Contains(signal.Id)).Select(signal => signal.ToWaveform()).ToImmutableArray();
    }

    public async partial Task<IReadOnlyList<SignalDefinition>> ResolveAsync(
        SignalSelection selection, CancellationToken cancellationToken)
    {
        var signals = await GetAllAsync(cancellationToken);
        return signals.Where(selection.Includes).ToImmutableArray();
    }

    public partial Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
        SaveAsync([signal], cancellationToken);

    public async partial Task SaveAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken)
    {
        var batch = signals.ToImmutableArray();
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            var existing = (await store.LoadSignalsAsync(cancellationToken)).ToDictionary(signal => signal.Id);
            var changes = GetWaveformChanges(batch, existing);
            await store.SaveSignalsAsync(batch, cancellationToken);
            if (changes.Count > 0)
                NotifyWaveformsChanged(new WaveformChangeSet(changes));
        }
        finally
        {
            writeGate.Release();
        }
    }

    public async partial Task DeleteAsync(Guid signalId, CancellationToken cancellationToken)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await store.DeleteSignalAsync(signalId, cancellationToken);
        }
        finally
        {
            writeGate.Release();
        }
    }

    private void NotifyWaveformsChanged(IWaveformChangeSet changes)
    {
        var handlers = waveformsChanged;
        if (handlers is null)
            return;

        foreach (Action<IWaveformChangeSet> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(changes);
            }
            catch (Exception)
            {
                // Запись уже завершена. Диагностику ошибок обработчиков добавим отдельно.
            }
        }
    }

    private static List<SignalWaveform> GetWaveformChanges(
        IReadOnlyList<SignalDefinition> batch, IReadOnlyDictionary<Guid, SignalDefinition> existing)
    {
        var changes = new List<SignalWaveform>();
        var ids = new HashSet<Guid>();
        foreach (var signal in batch)
        {
            if (!ids.Add(signal.Id))
                throw new ArgumentException($"Сигнал {signal.Id} повторяется в пакете.", nameof(batch));

            if (!existing.TryGetValue(signal.Id, out var previous))
                continue;

            if (previous.DataType != signal.DataType)
                throw new InvalidOperationException($"Нельзя изменить тип данных сигнала {signal.Id}.");

            if (previous.Grid != signal.Grid || previous.SubmitInterval != signal.SubmitInterval ||
                !SourcesMatch(previous.Source, signal.Source))
            {
                changes.Add(signal.ToWaveform());
            }
        }
        return changes;
    }

    private static bool SourcesMatch(SignalSourceDefinition previous, SignalSourceDefinition current)
    {
        if (previous is ManualSourceDefinition oldManual && current is ManualSourceDefinition newManual)
        {
            return oldManual.PointStep == newManual.PointStep &&
                   oldManual.Interpolation == newManual.Interpolation &&
                   oldManual.Points.AsSpan().SequenceEqual(newManual.Points.AsSpan());
        }
        return previous == current;
    }
}
