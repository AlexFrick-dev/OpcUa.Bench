using System.Threading.Channels;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

public sealed record ServerFault(Guid ServerId, Guid InstanceId, Exception Error);

/// <summary>Общий канал отказов. Обработчик ошибок не выполняется в стеке Submit.</summary>
public sealed class ServerFaultChannel
{
    private readonly Channel<ServerFault> channel = Channel.CreateUnbounded<ServerFault>(
        new UnboundedChannelOptions { AllowSynchronousContinuations = false });

    public ChannelReader<ServerFault> Reader => channel.Reader;

    internal ISampleBatchSink Observe(Guid serverId, Guid instanceId, IOpcUaServerInstance server) =>
        new Sink(serverId, instanceId, server, channel.Writer);

    private sealed class Sink(Guid serverId, Guid instanceId, IOpcUaServerInstance server,
        ChannelWriter<ServerFault> writer) : ISampleBatchSink
    {
        private int faulted;

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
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
