using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

public sealed partial class SignalSchedule
{
    public partial SignalSchedule(SignalDefinition signal, ISampleSourceFactory sources,
        PublicationClock clock, TimeSpan connectedAt);

    public partial TimeSpan NextDeadline { get; }
    public partial long GetPendingCount(TimeSpan elapsed);
    public partial int SubmitDue(TimeSpan elapsed, Span<SignalSample> buffer, ISampleBatchSink destination);
}
