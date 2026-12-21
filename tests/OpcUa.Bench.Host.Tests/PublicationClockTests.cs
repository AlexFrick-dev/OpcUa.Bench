using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// PublicationClock фиксирует время UTC при создании и сохраняет его в StartedAt.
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
}
