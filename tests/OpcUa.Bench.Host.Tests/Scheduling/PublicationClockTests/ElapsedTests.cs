using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Tests.Scheduling;

namespace OpcUa.Bench.Host.Tests.Scheduling.PublicationClockTests;

/// <summary>
/// Elapsed показывает, сколько времени прошло с момента создания часов.
/// </summary>
public sealed class ElapsedTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

    [Fact]
    public void ElapsedIsMeasuredFromCreationTime()
    {
        var time = new FakeTimeProvider();
        time.Advance(TimeSpan.FromHours(1));

        var clock = new PublicationClock(time);
        time.Advance(TimeSpan.FromMilliseconds(75));

        Assert.Equal(TimeSpan.FromMilliseconds(75), clock.Elapsed);
    }

    [Fact]
    public void UtcCorrectionDoesNotMoveThePublicationClock()
    {
        var time = new TestTime();
        var clock = new PublicationClock(time);
        time.Utc = Start.AddSeconds(-2);
        time.Timestamp = TimeSpan.FromMilliseconds(123).Ticks;
        Assert.Equal(Start, clock.GetTimestamp(TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromMilliseconds(123), clock.Elapsed);
    }
}
