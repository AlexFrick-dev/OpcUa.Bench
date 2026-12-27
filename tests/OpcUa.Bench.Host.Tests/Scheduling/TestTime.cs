namespace OpcUa.Bench.Host.Tests.Scheduling;

internal sealed class TestTime : TimeProvider
{
    public DateTimeOffset Utc { get; set; } = DateTimeOffset.UnixEpoch;
    public long Timestamp { get; set; }
    public override DateTimeOffset GetUtcNow() => Utc;
    public override long GetTimestamp() => Timestamp;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
}
