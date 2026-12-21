using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.PublicationClockTests;

/// <summary>
/// Elapsed показывает, сколько времени прошло с момента создания часов.
/// </summary>
public sealed class PublicationClockTests
{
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
