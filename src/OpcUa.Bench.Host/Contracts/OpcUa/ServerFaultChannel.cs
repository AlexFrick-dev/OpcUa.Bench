using System.Threading.Channels;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

public sealed partial class ServerFaultChannel
{
    public partial ChannelReader<ServerFault> Reader { get; }

    private sealed partial class Sink : ISampleBatchSink
    {
        public partial Sink(Guid serverId, Guid instanceId, IOpcUaServerInstance server,
            ChannelWriter<ServerFault> writer);
        public partial void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples);
    }
}
