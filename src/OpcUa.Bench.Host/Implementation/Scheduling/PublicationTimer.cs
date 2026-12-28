namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Однократный таймер на общей шкале времени публикации.</summary>
public sealed partial class PublicationTimer : IDisposable
{
    private readonly PublicationClock clock;
    private readonly Action callback;
    private readonly ITimer timer;
    private readonly Lock gate = new();
    private TimeSpan? pendingDeadline;
    private bool disposed;

    internal PublicationTimer(PublicationClock clock, TimeProvider timeProvider, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        this.clock = clock;
        this.callback = callback;
        timer = timeProvider.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Задаёт или заменяет срок пробуждения, отсчитываемый от запуска приложения.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Срок меньше нуля.</exception>
    public partial void SetDeadline(TimeSpan deadline)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentOutOfRangeException.ThrowIfLessThan(deadline, TimeSpan.Zero);
            ArmOrQueueWakeup(deadline, clock.Elapsed);
        }
    }

    private void ArmOrQueueWakeup(TimeSpan deadline, TimeSpan now)
    {
        if (now < deadline)
        {
            // Длинное ожидание разбиваем на части. В OnTimer снова сверяемся с исходным сроком.
            var milliseconds = Math.Min(Math.Ceiling((deadline - now).TotalMilliseconds), int.MaxValue);
            timer.Change(TimeSpan.FromMilliseconds(milliseconds), Timeout.InfiniteTimeSpan);

            // Срок мог наступить между чтением часов и установкой таймера.
            if (clock.Elapsed < deadline)
            {
                pendingDeadline = deadline;
                return;
            }
        }

        StopWaiting();
        ThreadPool.QueueUserWorkItem(static action => action(), callback, preferLocal: false);
    }

    private void OnTimer(object? state)
    {
        lock (gate)
        {
            if (pendingDeadline is not { } deadline)
                return;

            // В очереди мог остаться вызов от предыдущей установки.
            var now = clock.Elapsed;
            if (now < deadline)
            {
                ArmOrQueueWakeup(deadline, now);
                return;
            }

            pendingDeadline = null;
        }

        // Пока обработчик работает, другие потоки могут переустановить или освободить таймер.
        callback();
    }

    /// <summary>Отменяет ожидание до следующего вызова SetDeadline.</summary>
    public partial void Disable()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            StopWaiting();
        }
    }

    private void StopWaiting()
    {
        pendingDeadline = null;
        timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Отменяет ожидание и освобождает ресурсы таймера.</summary>
    public partial void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;

            disposed = true;
            pendingDeadline = null;
            timer.Dispose();
        }
    }
}
