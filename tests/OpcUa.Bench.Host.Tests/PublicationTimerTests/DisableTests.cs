using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.PublicationTimerTests;

/// <summary>
/// Disable отменяет ожидание. Повторное отключение безопасно.
/// Следующий вызов SetDeadline снова активирует таймер.
/// Новый таймер можно отключить до первой установки срока.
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
}
