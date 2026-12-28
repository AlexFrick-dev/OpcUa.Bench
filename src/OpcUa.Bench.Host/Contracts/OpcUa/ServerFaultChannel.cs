using System.Threading.Channels;

namespace OpcUa.Bench.Host.OpcUa;

public sealed partial class ServerFaultChannel
{
    public partial ChannelReader<ServerFault> Reader { get; }
}
