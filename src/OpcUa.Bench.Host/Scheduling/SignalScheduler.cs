using System.Threading.Channels;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

public sealed class SignalScheduler : ISignalScheduler, IAsyncDisposable
{
    private readonly ISampleSourceFactory sources;
    private readonly PublicationClock clock;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Channel<bool> wakeup = Channel.CreateBounded<bool>(1);
    private readonly Task worker;
    private Dictionary<Guid, ScheduledPublication> active = [];
    private PriorityQueue<ScheduledPublication, TimeSpan> queue = new();
    private SignalSample[] buffer = [];
    private bool stopped;

    public SignalScheduler(ISampleSourceFactory sources, TimeProvider timeProvider)
    {
        this.sources = sources;
        clock = new PublicationClock(timeProvider);
        worker = Task.Run(() => RunAsync(timeProvider));
    }

    public async Task ApplyAsync(IReadOnlyList<SignalPublication> publications, CancellationToken cancellationToken)
    {
        var start = clock.Elapsed;
        // Изменение состава получателей и передача пачки исключают друг друга.
        await gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(stopped, this);
            if (worker.IsCompleted)
                await worker;
            if (publications.Count == 0)
                return;

            var next = new Dictionary<Guid, ScheduledPublication>(active);
            foreach (var (signal, sinks) in publications)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (sinks.Count == 0)
                {
                    next.Remove(signal.Id);
                    continue;
                }

                // Действующее расписание сохраняет позицию. Новые сигналы пакета
                // начинают воспроизведение одновременно с нулевого отсчёта.
                var destinations = sinks.ToArray();
                next[signal.Id] = active.TryGetValue(signal.Id, out var current)
                    ? current with { Sinks = destinations }
                    : new ScheduledPublication(new SignalSchedule(signal, sources, clock.GetTimestamp(start)),
                        start, destinations);
            }

            var deadlines = new PriorityQueue<ScheduledPublication, TimeSpan>(
                next.Values.Select(entry => (entry, entry.NextDeadline)));
            cancellationToken.ThrowIfCancellationRequested();
            active = next;
            queue = deadlines;
            wakeup.Writer.TryWrite(true);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task RunAsync(TimeProvider timeProvider)
    {
        using var timer = timeProvider.CreateTimer(_ => wakeup.Writer.TryWrite(true), null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        await foreach (var _ in wakeup.Reader.ReadAllAsync())
            await PublishDueAsync(timer);
    }

    private async Task PublishDueAsync(ITimer timer)
    {
        while (true)
        {
            await gate.WaitAsync();
            try
            {
                if (!queue.TryPeek(out var entry, out var deadline))
                {
                    timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                    buffer = [];
                    return;
                }

                var now = clock.Elapsed;
                if (now < deadline)
                {
                    var milliseconds = Math.Min(Math.Ceiling((deadline - now).TotalMilliseconds), int.MaxValue);
                    timer.Change(TimeSpan.FromMilliseconds(milliseconds), Timeout.InfiniteTimeSpan);
                    // Срок мог наступить между чтением часов и установкой таймера.
                    if (clock.Elapsed < deadline)
                        return;
                    continue;
                }

                var elapsed = now - entry.Start;
                int count = checked((int)entry.Schedule.GetPendingCount(elapsed));
                if (buffer.Length < count)
                    buffer = new SignalSample[count];

                entry.Schedule.SubmitDue(elapsed, buffer, entry);
                queue.DequeueEnqueue(entry, entry.NextDeadline);
            }
            finally
            {
                gate.Release();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try
        {
            stopped = true;
            active.Clear();
            queue.Clear();
            buffer = [];
            wakeup.Writer.TryComplete();
        }
        finally
        {
            gate.Release();
        }
        await worker;
    }

    private sealed record ScheduledPublication(SignalSchedule Schedule, TimeSpan Start, ISampleBatchSink[] Sinks)
        : ISampleBatchSink
    {
        public TimeSpan NextDeadline => Start + Schedule.NextDeadline;

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            foreach (var sink in Sinks)
                sink.Submit(signalId, samples);
        }
    }
}
