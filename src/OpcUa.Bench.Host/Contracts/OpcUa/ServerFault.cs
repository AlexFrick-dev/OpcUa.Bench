namespace OpcUa.Bench.Host.OpcUa;

public sealed record ServerFault(Guid ServerId, Guid InstanceId, Exception Error);
