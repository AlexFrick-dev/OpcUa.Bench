using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.Scheduling.PublicationTimerTests;

/// <summary>
/// Dispose отменяет ожидание и освобождает ресурсы таймера. Повторный вызов безопасен.
/// После освобождения таймера SetDeadline и Disable выбрасывают ObjectDisposedException.
/// Таймер можно освободить до первой установки срока и после срабатывания.
/// Dispose не дожидается завершения выполняющегося обработчика.
/// Вызов, поставленный в очередь до Dispose, может выполниться после него без исключения.
/// </summary>
public sealed class DisposeTests
{
    private sealed class TimeProviderSpy : FakeTimeProvider
    {
        public List<TimerSpy> CreateTimerCalls { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timerSpy = new TimerSpy(base.CreateTimer(callback, state, dueTime, period));
            CreateTimerCalls.Add(timerSpy);
            return timerSpy;
        }
    }

    private sealed class TimerSpy(ITimer timer) : ITimer
    {
        public bool IsDisposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => timer.Change(dueTime, period);

        public void Dispose()
        {
            timer.Dispose();
            IsDisposed = true;
        }

        public async ValueTask DisposeAsync()
        {
            await timer.DisposeAsync();
            IsDisposed = true;
        }
    }

    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);
    private readonly FakeTimeProvider timeFake = new();

    [Fact]
    public void DisposeCancelsScheduledWakeup()
    {
        var clock = new PublicationClock(timeFake);
        var callbackCount = 0;
        var timer = clock.CreateTimer(() => Interlocked.Increment(ref callbackCount));
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        timer.Dispose();
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Equal(0, Volatile.Read(ref callbackCount));
    }

    [Fact]
    public void DisposeReleasesUnderlyingTimer()
    {
        var timeSpy = new TimeProviderSpy();
        var clock = new PublicationClock(timeSpy);
        var timer = clock.CreateTimer(() => { });
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        var timerSpy = Assert.Single(timeSpy.CreateTimerCalls);
        Assert.False(timerSpy.IsDisposed);

        timer.Dispose();

        Assert.True(timerSpy.IsDisposed);
    }

    [Fact]
    public void DisposeOnNewTimerIsSafe()
    {
        var clock = new PublicationClock(timeFake);
        var timer = clock.CreateTimer(() => { });

        var exception = Record.Exception(timer.Dispose);

        Assert.Null(exception);
    }

    [Fact]
    public async Task DisposeAfterTimerHasFiredIsSafe()
    {
        var clock = new PublicationClock(timeFake);
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timer = clock.CreateTimer(() => fired.TrySetResult());
        var deadline = TimeSpan.FromMilliseconds(100);
        timer.SetDeadline(deadline);
        timeFake.Advance(deadline);
        await fired.Task.WaitAsync(TestTimeout);

        var exception = Record.Exception(timer.Dispose);

        Assert.Null(exception);
    }

    [Fact]
    public void DisposeCanBeCalledRepeatedly()
    {
        var clock = new PublicationClock(timeFake);
        var timer = clock.CreateTimer(() => { });
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timer.Dispose();

        var exception = Record.Exception(timer.Dispose);

        Assert.Null(exception);
    }

    [Fact]
    public async Task DisposeDoesNotWaitForRunningCallback()
    {
        var queuedTimeFake = new QueuedTimeProviderFake();
        var clock = new PublicationClock(queuedTimeFake);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowReturn = new ManualResetEventSlim();
        var timer = clock.CreateTimer(() =>
        {
            started.TrySetResult();
            finished.TrySetResult(allowReturn.Wait(TestTimeout * 3));
        });
        var deadline = TimeSpan.FromMilliseconds(100);
        timer.SetDeadline(deadline);
        queuedTimeFake.Advance(deadline);

        var dispatch = Task.Run(queuedTimeFake.RunNextCallback);
        try
        {
            await started.Task.WaitAsync(TestTimeout);
            await Task.Run(timer.Dispose).WaitAsync(TestTimeout);
            Assert.False(finished.Task.IsCompleted);
        }
        finally
        {
            allowReturn.Set();
            await dispatch.WaitAsync(TestTimeout);
        }

        Assert.True(await finished.Task.WaitAsync(TestTimeout));
    }

    [Fact]
    public void PreviouslyQueuedCallbackIsSafeAfterDispose()
    {
        var queuedTimeFake = new QueuedTimeProviderFake();
        var clock = new PublicationClock(queuedTimeFake);
        var timer = clock.CreateTimer(() => { });
        var deadline = TimeSpan.FromMilliseconds(100);
        timer.SetDeadline(deadline);
        queuedTimeFake.Advance(deadline);

        timer.Dispose();
        var exception = Record.Exception(queuedTimeFake.RunNextCallback);

        Assert.Null(exception);
    }

    [Fact]
    public void SetDeadlineAfterDisposeThrowsObjectDisposedException()
    {
        var clock = new PublicationClock(timeFake);
        var timer = clock.CreateTimer(() => { });
        timer.Dispose();

        Assert.Throws<ObjectDisposedException>(() => timer.SetDeadline(TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public void DisableAfterDisposeThrowsObjectDisposedException()
    {
        var clock = new PublicationClock(timeFake);
        var timer = clock.CreateTimer(() => { });
        timer.Dispose();

        Assert.Throws<ObjectDisposedException>(timer.Disable);
    }
}
