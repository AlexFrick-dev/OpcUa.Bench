using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.PublicationTimerTests;

/// <summary>
/// Dispose отменяет ожидание и освобождает ресурсы таймера. Повторный вызов безопасен.
/// После освобождения таймера SetDeadline и Disable выбрасывают ObjectDisposedException.
/// </summary>
public sealed class DisposeTests
{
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
}
