using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

public sealed partial class SignalScheduler : ISignalScheduler, IAsyncDisposable
{
    public partial SignalScheduler(ISampleSourceFactory sources, PublicationClock clock);
    public partial SignalScheduler(ISampleSourceFactory sources, PublicationClock clock, ISignalCatalog? catalog);

    public partial Task SetSignalsAsync(
        ISampleBatchSink sink, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken);

    public partial ValueTask DisposeAsync();

    private sealed partial record ScheduledPublication : ISampleBatchSink
    {
        public partial SignalSchedule Schedule { get; init; }
        public partial ISampleBatchSink[] Sinks { get; init; }
        public partial ScheduledPublication(SignalSchedule schedule, ISampleBatchSink[] sinks);
        public partial void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples);
    }
}
