using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.Scheduling.PublicationTimerTests;

/// <summary>
/// Disable отменяет ожидание. Повторное отключение безопасно.
/// Следующий вызов SetDeadline снова активирует таймер.
/// Новый таймер можно отключить до первой установки срока.
/// Отключение после срабатывания не вызывает повторного пробуждения.
/// Обработчик, попавший в очередь до отключения, не отменяет срок после повторной активации.
/// </summary>
public sealed class DisableTests
{
    private readonly FakeTimeProvider timeFake = new();
    private readonly Channel<TimeSpan> wakeups = Channel.CreateUnbounded<TimeSpan>();

    private PublicationTimer CreateTimer(TimeProvider timeProvider)
    {
        var clock = new PublicationClock(timeProvider);
        return clock.CreateTimer(() => wakeups.Writer.TryWrite(clock.Elapsed));
    }

    private Task<TimeSpan> ReadWakeupAsync() =>
        wakeups.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public void DisableCancelsScheduledWakeup()
    {
        using var timer = CreateTimer(timeFake);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        timer.Disable();
        timeFake.Advance(TimeSpan.FromMilliseconds(50));

        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public void DisableOnNewTimerIsSafe()
    {
        using var timer = CreateTimer(timeFake);

        timer.Disable();
        timeFake.Advance(TimeSpan.FromDays(1));

        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task DisableAfterTimerHasFiredIsSafe()
    {
        using var timer = CreateTimer(timeFake);
        var deadline = TimeSpan.FromMilliseconds(100);
        timer.SetDeadline(deadline);
        timeFake.Advance(deadline);
        Assert.Equal(deadline, await ReadWakeupAsync());

        timer.Disable();
        timeFake.Advance(TimeSpan.FromDays(1));

        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public void DisableCanBeCalledRepeatedly()
    {
        using var timer = CreateTimer(timeFake);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));

        timer.Disable();
        timer.Disable();
        timeFake.Advance(TimeSpan.FromMilliseconds(100));

        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task SetDeadlineReactivatesDisabledTimer()
    {
        using var timer = CreateTimer(timeFake);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        timeFake.Advance(TimeSpan.FromMilliseconds(50));
        timer.Disable();
        timeFake.Advance(TimeSpan.FromMilliseconds(70));

        var newDeadline = TimeSpan.FromMilliseconds(150);
        timer.SetDeadline(newDeadline);
        timeFake.Advance(TimeSpan.FromMilliseconds(30));

        Assert.Equal(newDeadline, await ReadWakeupAsync());
        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public async Task PreviouslyQueuedCallbackDoesNotCancelDeadlineAfterReactivation()
    {
        var queuedTimeFake = new QueuedTimeProviderFake();
        using var timer = CreateTimer(queuedTimeFake);
        timer.SetDeadline(TimeSpan.FromMilliseconds(100));
        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(100));

        timer.Disable();
        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(20));
        var newDeadline = TimeSpan.FromMilliseconds(150);
        timer.SetDeadline(newDeadline);

        // В 130 мс выполняем обработчик, попавший в очередь до отключения.
        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(10));
        queuedTimeFake.RunNextCallback();
        queuedTimeFake.Advance(TimeSpan.FromMilliseconds(20));
        queuedTimeFake.RunNextCallback();

        var wakeup = await ReadWakeupAsync();
        if (wakeup < newDeadline)
            wakeup = await ReadWakeupAsync();
        Assert.Equal(newDeadline, wakeup);
    }
}
