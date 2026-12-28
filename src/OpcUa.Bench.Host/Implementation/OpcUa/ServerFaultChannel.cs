using System.Threading.Channels;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Общий канал отказов. Обработчик ошибок не выполняется в стеке Submit.</summary>
public sealed partial class ServerFaultChannel
{
    private readonly Channel<ServerFault> channel = Channel.CreateUnbounded<ServerFault>(
        new UnboundedChannelOptions { AllowSynchronousContinuations = false });

    public partial ChannelReader<ServerFault> Reader => channel.Reader;

    internal ISampleBatchSink Observe(Guid serverId, Guid instanceId, IOpcUaServerInstance server) =>
        new Sink(serverId, instanceId, server, channel.Writer);

    private sealed class Sink(Guid serverId, Guid instanceId, IOpcUaServerInstance server,
        ChannelWriter<ServerFault> writer) : ISampleBatchSink
    {
        private int faulted;

        void ISampleBatchSink.Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            if (Volatile.Read(ref faulted) != 0)
                return;

            try
            {
                server.Submit(signalId, samples);
            }
            catch (Exception error)
            {
                // Только первый отказ за время жизни экземпляра попадает в канал.
                if (Interlocked.Exchange(ref faulted, 1) == 0)
                    writer.TryWrite(new ServerFault(serverId, instanceId, error));
            }
        }
    }
}
