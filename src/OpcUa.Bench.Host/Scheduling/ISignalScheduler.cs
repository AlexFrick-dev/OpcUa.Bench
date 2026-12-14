using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Scheduling;

public interface ISignalScheduler
{
    /// <summary>
    /// Регистрирует весь набор с общим моментом старта. При ошибке или отмене
    /// регистрации в расписании не остаётся ни одной публикации этого запуска.
    /// </summary>
    /// <returns>
    /// Регистрация принадлежит экземпляру сервера. DisposeAsync снимает весь набор
    /// и дожидается завершения текущего Submit до освобождения нод сервера.
    /// </returns>
    Task<IAsyncDisposable> RegisterAsync(
        IReadOnlyList<SignalDefinition> signals,
        ISampleBatchSink destination,
        CancellationToken cancellationToken);
}
