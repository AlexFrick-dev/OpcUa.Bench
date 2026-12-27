using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.Scheduling.PublicationClockTests;

/// <summary>
/// CreateTimer создаёт независимые таймеры на общей шкале времени.
/// Каждый таймер вызывает свой обработчик в установленный для него срок.
/// Если вместо обработчика передать null, CreateTimer выбрасывает ArgumentNullException.
/// </summary>
public sealed class CreateTimerTests
{
    [Fact]
    public async Task CreateTimerCreatesIndependentTimers()
    {
        var timeFake = new FakeTimeProvider();
        var clock = new PublicationClock(timeFake);
        var wakeups = Channel.CreateUnbounded<(int Timer, TimeSpan Elapsed)>();
        var timeout = TimeSpan.FromSeconds(5);
        using var first = clock.CreateTimer(() => wakeups.Writer.TryWrite((1, clock.Elapsed)));
        using var second = clock.CreateTimer(() => wakeups.Writer.TryWrite((2, clock.Elapsed)));

        var firstDeadline = TimeSpan.FromMilliseconds(100);
        var secondDeadline = TimeSpan.FromMilliseconds(150);
        first.SetDeadline(firstDeadline);
        second.SetDeadline(secondDeadline);

        timeFake.Advance(firstDeadline);
        Assert.Equal((1, firstDeadline), await wakeups.Reader.ReadAsync().AsTask().WaitAsync(timeout));
        Assert.False(wakeups.Reader.TryPeek(out _));

        timeFake.Advance(secondDeadline - firstDeadline);
        Assert.Equal((2, secondDeadline), await wakeups.Reader.ReadAsync().AsTask().WaitAsync(timeout));
        Assert.False(wakeups.Reader.TryPeek(out _));
    }

    [Fact]
    public void CreateTimerRejectsNullCallback()
    {
        var clock = new PublicationClock(new FakeTimeProvider());

        Assert.Throws<ArgumentNullException>("callback", () => clock.CreateTimer(null!));
    }
}
