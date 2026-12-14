using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.OpcUa;

public sealed record OpcUaServerConfiguration(
    Guid Id,
    int Port,
    uint MaxNotificationsPerPublish,
    uint NotificationQueueSize,
    SignalSelection Selection);
