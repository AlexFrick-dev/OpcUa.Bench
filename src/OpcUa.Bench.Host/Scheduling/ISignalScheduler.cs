using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Определение сигнала и полный список его получателей.</summary>
public sealed record SignalPublication(SignalDefinition Signal, IReadOnlyList<ISampleBatchSink> Sinks);

public interface ISignalScheduler
{
    /// <summary>
    /// Создаёт расписания новых сигналов, обновляет параметры и получателей действующих.
    /// При сохранении типа данных форма, шаг и период сигнала меняются с момента входа
    /// в ApplyAsync включительно. Новые сетки отсчитываются от запуска приложения.
    /// Текущее окно завершается в прежний срок. Следующий срок определяет последнее
    /// принятое за окно значение SubmitInterval.
    /// Время входа едино для всего пакета. Перед просроченной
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
