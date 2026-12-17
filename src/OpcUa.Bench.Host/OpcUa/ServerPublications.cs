using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Собирает полные списки получателей сигналов для всех контроллеров серверов.</summary>
public sealed class ServerPublications(ISignalScheduler scheduler)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<Guid, SignalPublication> publications = [];

    /// <summary>
    /// Задаёт полный набор сигналов получателя. Пустой набор отключает его от всех публикаций.
    /// </summary>
    /// <exception cref="NotImplementedException">
    /// Повторная передача непустого набора для уже подключённого получателя пока не поддерживается.
    /// </exception>
    public async Task SetSignalsAsync(ISampleBatchSink sink, IReadOnlyList<SignalDefinition> signals,
        CancellationToken cancellationToken)
    {
        // Запуски и остановки разных серверов могут затрагивать один и тот же сигнал.
        await gate.WaitAsync(cancellationToken);
        try
        {
            var changes = GetChanges(sink, signals);
            await scheduler.ApplyAsync(changes, cancellationToken);

            foreach (var publication in changes)
            {
                if (publication.Sinks.Count == 0)
                    publications.Remove(publication.Signal.Id);
                else
                    publications[publication.Signal.Id] = publication;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Обновляет определение сигнала для всех его текущих получателей.</summary>
    /// <exception cref="NotImplementedException">Обновление определения пока не реализовано.</exception>
    public Task UpdateSignalAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
        throw new NotImplementedException("Изменение определения сигнала пока не реализовано.");

    private SignalPublication[] GetChanges(ISampleBatchSink sink, IReadOnlyList<SignalDefinition> signals)
    {
        var current = publications.Values.Where(p => p.Sinks.Any(s => s == sink));
        if (signals.Count == 0)
            return current.Select(p => p with { Sinks = p.Sinks.Where(s => s != sink).ToArray() }).ToArray();

        if (current.Any())
            throw new NotImplementedException("Изменение набора сигналов работающего сервера пока не реализовано.");

        return signals.Select(signal => publications.TryGetValue(signal.Id, out var publication)
            ? publication with { Sinks = [.. publication.Sinks, sink] }
            : new SignalPublication(signal, [sink])).ToArray();
    }
}
