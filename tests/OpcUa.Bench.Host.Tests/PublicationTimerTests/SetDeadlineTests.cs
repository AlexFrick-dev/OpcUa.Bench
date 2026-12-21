using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.PublicationTimerTests;

/// <summary>
/// PublicationTimer создаётся отключённым. SetDeadline задаёт или заменяет срок
/// однократного пробуждения. Обработчик вызывается не раньше этого срока.
/// </summary>
public sealed class SetDeadlineTests
{
    [Fact]
    public void TimerIsDisabledOnCreation()
    {
        var timeFake = new FakeTimeProvider();
        var clock = new PublicationClock(timeFake);
        var callbackCount = 0;

        using var timer = clock.CreateTimer(() => callbackCount++);

        timeFake.Advance(TimeSpan.FromDays(1));

        Assert.Equal(0, callbackCount);
    }
}
