namespace OpcUa.Bench.Host.Scheduling;

public sealed partial class PublicationClock
{
    public partial PublicationClock(TimeProvider timeProvider);
    public partial TimeSpan Elapsed { get; }
    public partial DateTimeOffset GetTimestamp(TimeSpan elapsed);
    public partial PublicationTimer CreateTimer(Action callback);
}
