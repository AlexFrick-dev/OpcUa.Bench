namespace OpcUa.Bench.Host.Scheduling;

public interface ISignalScheduler
{
    /// <summary>
    /// Заменяет полный набор сигналов получателя по идентификаторам.
    /// Для сигналов без расписания планировщик загружает начальные настройки из каталога.
    /// Пустой набор отключает получателя от всех сигналов.
    /// К завершению операции все начатые вызовы Submit для отключённых сигналов этого получателя завершены.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// Набор содержит повторяющийся ID или сигнал без расписания отсутствует в каталоге.
    /// Прежние назначения сохраняются.
    /// </exception>
    Task SetSignalsAsync(
        ISampleBatchSink sink,
        IReadOnlyList<Guid> signalIds,
        CancellationToken cancellationToken);

}
