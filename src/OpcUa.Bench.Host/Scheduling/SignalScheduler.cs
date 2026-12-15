using System.Threading.Channels;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

public sealed class SignalScheduler(ISampleSourceFactory sources, TimeProvider timeProvider) : ISignalScheduler
{
    public Task<IAsyncDisposable> RegisterAsync(
        IReadOnlyList<SignalDefinition> signals,
        ISampleBatchSink destination,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var clock = new PublicationClock(timeProvider);
        var queue = new PriorityQueue<SignalSchedule, TimeSpan>(signals.Count);
        foreach (var signal in signals)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var schedule = new SignalSchedule(signal, sources, clock.StartedAt);
            queue.Enqueue(schedule, schedule.NextDeadline);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IAsyncDisposable>(new Registration(queue, clock, timeProvider, destination));
    }

    private sealed class Registration : IAsyncDisposable
    {
        private readonly Channel<bool> wakeup = Channel.CreateBounded<bool>(1);
        private readonly Task worker;
        private volatile bool stopped;

        public Registration(PriorityQueue<SignalSchedule, TimeSpan> queue, PublicationClock clock,
            TimeProvider timeProvider, ISampleBatchSink destination)
        {
            worker = Task.Run(() => RunAsync(queue, clock, timeProvider, destination));
        }

        private async Task RunAsync(PriorityQueue<SignalSchedule, TimeSpan> queue, PublicationClock clock,
            TimeProvider timeProvider, ISampleBatchSink destination)
        {
            using var timer = timeProvider.CreateTimer(_ => wakeup.Writer.TryWrite(true), null,
                Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            SignalSample[] buffer = [];
            while (!stopped && queue.TryPeek(out var schedule, out var deadline))
            {
                var elapsed = clock.Elapsed;
                if (elapsed < deadline)
                {
                    var milliseconds = Math.Min(Math.Ceiling((deadline - elapsed).TotalMilliseconds), int.MaxValue);
                    timer.Change(TimeSpan.FromMilliseconds(milliseconds), Timeout.InfiniteTimeSpan);
                    // Срок мог наступить между чтением часов и установкой таймера.
                    if (clock.Elapsed < deadline && await wakeup.Reader.WaitToReadAsync())
                        wakeup.Reader.TryRead(out _);
                    continue;
                }

                int count = checked((int)schedule.GetPendingCount(elapsed));
                if (buffer.Length < count)
                    buffer = new SignalSample[count];

                schedule.SubmitDue(elapsed, buffer, destination);
                queue.DequeueEnqueue(schedule, schedule.NextDeadline);
            }
        }

        public ValueTask DisposeAsync()
        {
            stopped = true;
            wakeup.Writer.TryComplete();
            return new ValueTask(worker);
        }
    }
}
