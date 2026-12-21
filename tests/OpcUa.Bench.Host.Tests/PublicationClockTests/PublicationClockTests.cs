using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.PublicationClockTests;

/// <summary>
/// PublicationClock фиксирует время UTC при создании и сохраняет его в StartedAt.
/// Elapsed показывает, сколько времени прошло с момента создания часов.
/// </summary>
public sealed class PublicationClockTests
{
    [Fact]
    public void StartedAtIsFixedAtCreationTime()
    {
        var start = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var time = new FakeTimeProvider(start);

        var clock = new PublicationClock(time);
        time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(start, clock.StartedAt);
    }

    [Fact]
    public void ElapsedIsMeasuredFromCreationTime()
    {
        var time = new FakeTimeProvider();
        time.Advance(TimeSpan.FromHours(1));

        var clock = new PublicationClock(time);
        time.Advance(TimeSpan.FromMilliseconds(75));

        Assert.Equal(TimeSpan.FromMilliseconds(75), clock.Elapsed);
    }
}
