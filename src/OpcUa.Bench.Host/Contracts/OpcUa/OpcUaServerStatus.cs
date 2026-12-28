namespace OpcUa.Bench.Host.OpcUa;

public sealed record OpcUaServerStatus(
    Guid ServerId,
    OpcUaServerState State,
    DateTimeOffset? StartedAt,
    string? Error)
{
    public Guid? InstanceId { get; init; }
}
