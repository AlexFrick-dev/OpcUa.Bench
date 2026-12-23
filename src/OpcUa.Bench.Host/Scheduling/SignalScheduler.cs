using System.Collections.Immutable;
using System.Threading.Channels;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

public sealed class SignalScheduler : ISignalScheduler, IAsyncDisposable
{
    private readonly ISampleSourceFactory sources;
    private readonly PublicationClock clock;
    private readonly ISignalCatalog? catalog;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Channel<bool> wakeup = Channel.CreateBounded<bool>(1);
    private readonly Task worker;
    private Dictionary<Guid, ScheduledPublication> active = [];
    private PriorityQueue<ScheduledPublication, TimeSpan> queue = new();
    private SignalSample[] buffer = [];
    private readonly LinkedList<TaskCompletionSource> pendingChanges = new();
    private bool stopped;

    public SignalScheduler(ISampleSourceFactory sources, PublicationClock clock)
        : this(sources, clock, null)
    {
    }

    public SignalScheduler(ISampleSourceFactory sources, PublicationClock clock, ISignalCatalog? catalog)
    {
        this.sources = sources;
        this.clock = clock;
        this.catalog = catalog;
        worker = Task.Run(RunAsync);
    }

    public Task SetSignalsAsync(
        ISampleBatchSink sink, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var requested = signalIds.ToArray();
        return ChangePublicationsAsync((receivedAt, token) => PrepareAssignmentsAsync(sink, requested, receivedAt, token),
            cancellationToken);
    }

    public Task ApplyAsync(IReadOnlyList<SignalPublication> publications, CancellationToken cancellationToken) =>
        ChangePublicationsAsync((receivedAt, token) => new(PrepareBatch(publications, receivedAt, token)),
            cancellationToken);

    private async Task ChangePublicationsAsync(
        Func<TimeSpan, CancellationToken, ValueTask<Dictionary<Guid, ScheduledPublication>>> prepare,
        CancellationToken cancellationToken)
    {
        LinkedListNode<TaskCompletionSource> turn;
        TimeSpan receivedAt;
        lock (pendingChanges)
        {
            // Фиксируем время и место в очереди вместе, до ожидания текущего Submit.
            receivedAt = clock.Elapsed;
            turn = pendingChanges.AddLast(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            if (turn == pendingChanges.First)
                turn.Value.SetResult();
        }

        try
        {
            await turn.Value.Task.WaitAsync(cancellationToken);
            await gate.WaitAsync(cancellationToken);
            try
            {
                ObjectDisposedException.ThrowIf(stopped, this);
                if (worker.IsCompleted)
                    await worker;

                var next = await prepare(receivedAt, cancellationToken);
                if (ReferenceEquals(next, active))
                    return;

                var deadlines = new PriorityQueue<ScheduledPublication, TimeSpan>(
                    next.Values.Select(entry => (entry, entry.Schedule.NextDeadline)));
                cancellationToken.ThrowIfCancellationRequested();
                active = next;
                queue = deadlines;
            }
            finally
            {
                gate.Release();
            }
        }
        finally
        {
            lock (pendingChanges)
            {
                // При отмене из середины очереди текущий пакет продолжает работу.
                bool wasFirst = turn == pendingChanges.First;
                pendingChanges.Remove(turn);
                if (pendingChanges.First is null)
                    wakeup.Writer.TryWrite(true);
                else if (wasFirst)
                    pendingChanges.First.Value.SetResult();
            }
        }
    }

    private Dictionary<Guid, ScheduledPublication> PrepareBatch(IReadOnlyList<SignalPublication> publications,
        TimeSpan receivedAt, CancellationToken cancellationToken)
    {
        if (publications.Count == 0)
            return active;

        var next = new Dictionary<Guid, ScheduledPublication>(active);
        var signalIds = new HashSet<Guid>(publications.Count);
        foreach (var (signal, sinks) in publications)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!signalIds.Add(signal.Id))
                throw new ArgumentException($"Сигнал {signal.Id} повторяется в пакете.", nameof(publications));

            if (sinks.Count == 0)
            {
                next.Remove(signal.Id);
                continue;
            }

            var destinations = sinks.ToArray();
            if (HasDuplicateSinks(destinations))
                throw new ArgumentException($"У сигнала {signal.Id} повторяется получатель.", nameof(publications));

            var schedule = active.TryGetValue(signal.Id, out var current)
                ? current.Schedule.WithDefinition(signal, sources, receivedAt)
                : new SignalSchedule(signal, sources, clock, receivedAt);
            next[signal.Id] = new ScheduledPublication(schedule, destinations);
        }
        return next;
    }

    private async ValueTask<Dictionary<Guid, ScheduledPublication>> PrepareAssignmentsAsync(
        ISampleBatchSink sink, Guid[] signalIds, TimeSpan receivedAt, CancellationToken cancellationToken)
    {
        var requested = signalIds.ToHashSet();
        if (requested.Count != signalIds.Length)
            throw new ArgumentException("Идентификаторы сигналов в наборе должны быть уникальными.", nameof(signalIds));

        var newIds = signalIds.Where(id => !active.ContainsKey(id)).ToArray();
        var newWaveforms = await ReadNewWaveformsAsync(newIds, cancellationToken);
        var next = new Dictionary<Guid, ScheduledPublication>(active);

        foreach (var (id, publication) in active)
        {
            bool selected = requested.Contains(id);
            bool assigned = publication.Sinks.Contains(sink, ReferenceEqualityComparer.Instance);
            if (assigned == selected)
                continue;

            if (selected)
                next[id] = publication with { Sinks = [.. publication.Sinks, sink] };
            else if (publication.Sinks.Length == 1)
                next.Remove(id);
            else
                next[id] = publication with
                {
                    Sinks = publication.Sinks.Where(other => !ReferenceEquals(other, sink)).ToArray()
                };
        }

        foreach (var id in newIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var schedule = new SignalSchedule(newWaveforms[id], sources, clock, receivedAt);
            next.Add(id, new ScheduledPublication(schedule, [sink]));
        }
        return next;
    }

    private async ValueTask<IReadOnlyDictionary<Guid, SignalWaveform>> ReadNewWaveformsAsync(
        Guid[] signalIds, CancellationToken cancellationToken)
    {
        if (signalIds.Length == 0)
            return ImmutableDictionary<Guid, SignalWaveform>.Empty;

        var sourceCatalog = catalog ?? throw new InvalidOperationException("Планировщику требуется каталог сигналов.");
        var waveforms = (await sourceCatalog.GetWaveformsAsync(signalIds, cancellationToken))
            .ToDictionary(waveform => waveform.SignalId);
        foreach (var id in signalIds)
        {
            if (!waveforms.ContainsKey(id))
                throw new ArgumentException($"Сигнал {id} отсутствует в каталоге.", nameof(signalIds));
        }
        return waveforms;
    }

    private static bool HasDuplicateSinks(ISampleBatchSink[] sinks)
    {
        if (sinks.Length < 2)
            return false;

        var seen = new HashSet<ISampleBatchSink>(ReferenceEqualityComparer.Instance);
        foreach (var sink in sinks)
        {
            if (!seen.Add(sink))
                return true;
        }
        return false;
    }

    private async Task RunAsync()
    {
        using var timer = clock.CreateTimer(() => wakeup.Writer.TryWrite(true));
        await foreach (var _ in wakeup.Reader.ReadAllAsync())
            await PublishDueAsync(timer);
    }

    private async Task PublishDueAsync(PublicationTimer timer)
    {
        while (true)
        {
            await gate.WaitAsync();
            try
            {
                if (!queue.TryPeek(out var entry, out var deadline))
                {
                    timer.Disable();
                    buffer = [];
                    return;
                }

                TimeSpan now;
                lock (pendingChanges)
                {
                    // Накопившиеся пакеты могут изменить отсчёты даже в уже завершённом окне.
                    if (pendingChanges.Count != 0)
                        return;
                    now = clock.Elapsed;
                }

                if (now < deadline)
                {
                    timer.SetDeadline(deadline);
                    return;
                }

                int count = checked((int)entry.Schedule.GetPendingCount(now));
                if (buffer.Length < count)
                    buffer = new SignalSample[count];

                entry.Schedule.SubmitDue(now, buffer, entry);
                queue.DequeueEnqueue(entry, entry.Schedule.NextDeadline);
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

    private sealed record ScheduledPublication(SignalSchedule Schedule, ISampleBatchSink[] Sinks)
        : ISampleBatchSink
    {
        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            foreach (var sink in Sinks)
                sink.Submit(signalId, samples);
        }
    }
}
