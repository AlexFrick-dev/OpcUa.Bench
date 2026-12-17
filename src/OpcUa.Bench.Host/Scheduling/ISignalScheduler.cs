using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Определение сигнала и полный список его получателей.</summary>
public sealed record SignalPublication(SignalDefinition Signal, IReadOnlyList<ISampleBatchSink> Sinks);

public interface ISignalScheduler
{
    /// <summary>
    /// Создаёт расписания новых сигналов и обновляет состав получателей действующих.
    /// Пустой список получателей прекращает публикацию сигнала. К моменту завершения
    /// операции все вызовы Submit для отключённых пар «сигнал — получатель» завершены.
    /// </summary>
    Task ApplyAsync(
        IReadOnlyList<SignalPublication> publications,
        CancellationToken cancellationToken);
}
