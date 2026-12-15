namespace OpcUa.Bench.Host.OpcUa;

public enum OpcUaServerState
{
    Stopped,
    Starting,
    Running,
    Stopping,
    Faulted
}

public sealed record OpcUaServerStatus(
    Guid ServerId,
    OpcUaServerState State,
    DateTimeOffset? StartedAt,
    string? Error)
{
    public Guid? InstanceId { get; init; }
}
