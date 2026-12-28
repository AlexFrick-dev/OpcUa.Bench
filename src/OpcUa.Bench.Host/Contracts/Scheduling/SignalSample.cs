using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Scheduling;

public readonly record struct SignalSample(DateTimeOffset SourceTimestamp, SignalValue Value);
