using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Определение сигнала и полный список его получателей.</summary>
public sealed record SignalPublication(SignalDefinition Signal, IReadOnlyList<ISampleBatchSink> Sinks);

public interface ISignalScheduler
{
    /// <summary>
    /// Создаёт расписания новых сигналов, обновляет форму и получателей действующих.
    /// При неизменных типе данных и временных параметрах новая форма действует с момента
    /// входа в ApplyAsync включительно. Время едино для всего пакета. Перед просроченной
    /// публикацией планировщик учитывает все ожидающие изменения в порядке их поступления.
    /// Пустой список получателей прекращает публикацию сигнала. К моменту завершения
    /// операции все вызовы Submit для отключённых пар «сигнал — получатель» завершены.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// В пакете повторяется Signal.Id или один экземпляр получателя указан несколько раз
    /// для одного сигнала. Весь пакет отклоняется, прежние расписания и получатели сохраняются.
    /// </exception>
    Task ApplyAsync(
        IReadOnlyList<SignalPublication> publications,
        CancellationToken cancellationToken);
}
