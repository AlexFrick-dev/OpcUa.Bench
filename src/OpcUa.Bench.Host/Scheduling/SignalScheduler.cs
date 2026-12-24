using System.Collections.Immutable;
using System.Threading.Channels;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

public sealed class SignalScheduler : ISignalScheduler, IAsyncDisposable
{
    private delegate ValueTask<Dictionary<Guid, ScheduledPublication>> PrepareChange(
        TimeSpan receivedAt, CancellationToken cancellationToken);

    private readonly ISampleSourceFactory sources;
    private readonly PublicationClock clock;
    private readonly ISignalCatalog? catalog;
    private readonly Channel<bool> wakeup = Channel.CreateBounded<bool>(1);
    private readonly Task worker;
    private readonly LinkedList<(TimeSpan ReceivedAt, PrepareChange Prepare, CancellationToken Token,
        TaskCompletionSource? Completion)> pendingChanges = new();
    private Exception? stopReason;

    // Только worker читает и изменяет расписания и буфер публикации.
    private Dictionary<Guid, ScheduledPublication> active = [];
    private PriorityQueue<ScheduledPublication, TimeSpan> queue = new();
    private SignalSample[] buffer = [];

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
        if (catalog is not null)
            catalog.WaveformsChanged += OnWaveformsChanged;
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

    private void OnWaveformsChanged(IWaveformChangeSet changeSet) =>
        EnqueueChange((receivedAt, _) => new(PrepareWaveformChanges(changeSet, receivedAt)), default, null);

    private Task ChangePublicationsAsync(PrepareChange prepare, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = EnqueueChange(prepare, cancellationToken, completion);
        return cancellationToken.CanBeCanceled
            ? AwaitCompletionAsync(completion.Task, registration)
            : completion.Task;

        static async Task AwaitCompletionAsync(Task task, CancellationTokenRegistration registration)
        {
            using (registration)
                await task;
        }
    }

    private CancellationTokenRegistration EnqueueChange(
        PrepareChange prepare, CancellationToken token, TaskCompletionSource? completion)
    {
        lock (pendingChanges)
        {
            if (stopReason is not null)
            {
                completion?.SetException(stopReason);
                return default;
            }

            // Фиксируем время и место в очереди вместе, до завершения текущего Submit.
            var node = pendingChanges.AddLast((clock.Elapsed, prepare, token, completion));
            wakeup.Writer.TryWrite(true);
            if (!token.CanBeCanceled)
                return default;

            return token.Register(() =>
            {
                lock (pendingChanges)
                {
                    // После извлечения команды за отмену отвечает worker.
                    if (node.List is null)
                        return;
                    pendingChanges.Remove(node);
                    completion?.SetCanceled(token);
                }
            });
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

    private Dictionary<Guid, ScheduledPublication> PrepareWaveformChanges(
        IWaveformChangeSet changeSet, TimeSpan receivedAt)
    {
        var signalIds = changeSet.SignalIds.Where(active.ContainsKey).ToArray();
        if (signalIds.Length == 0)
            return active;

        var waveforms = changeSet.GetWaveforms(signalIds).ToDictionary(waveform => waveform.SignalId);
        Dictionary<Guid, ScheduledPublication>? next = null;
        foreach (var id in signalIds)
        {
            if (!waveforms.TryGetValue(id, out var waveform))
                throw new ArgumentException($"Снимок не содержит форму активного сигнала {id}.", nameof(changeSet));

            var current = active[id];
            var schedule = current.Schedule.WithWaveform(waveform, sources, receivedAt);
            if (ReferenceEquals(schedule, current.Schedule))
                continue;

            next ??= new(active);
            next[id] = current with { Schedule = schedule };
        }
        return next ?? active;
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
        try
        {
            using var timer = clock.CreateTimer(() => wakeup.Writer.TryWrite(true));
            await foreach (var _ in wakeup.Reader.ReadAllAsync())
            {
                await ApplyPendingChangesAsync();
                PublishDue(timer);
            }
        }
        catch (Exception error)
        {
            Stop(error);
            throw;
        }
        finally
        {
            active.Clear();
            queue.Clear();
            buffer = [];
        }
    }

    private async ValueTask ApplyPendingChangesAsync()
    {
        while (true)
        {
            TimeSpan receivedAt;
            PrepareChange prepare;
            CancellationToken token;
            TaskCompletionSource? completion;
            lock (pendingChanges)
            {
                if (pendingChanges.First is not { } first)
                    return;
                (receivedAt, prepare, token, completion) = first.Value;
                pendingChanges.RemoveFirst();
            }

            try
            {
                token.ThrowIfCancellationRequested();
                var next = await prepare(receivedAt, token);
                if (!ReferenceEquals(next, active))
                    ReplaceSchedules(next, token);
                completion?.SetResult();
            }
            catch (OperationCanceledException error)
            {
                completion?.SetCanceled(error.CancellationToken);
            }
            catch (Exception error)
            {
                // Ошибку команды возвращаем вызывающему. Для события каталога сохраняем прежние расписания.
                completion?.SetException(error);
            }
        }
    }

    private void ReplaceSchedules(Dictionary<Guid, ScheduledPublication> next, CancellationToken token)
    {
        var deadlines = new PriorityQueue<ScheduledPublication, TimeSpan>(
            next.Values.Select(entry => (entry, entry.Schedule.NextDeadline)));
        token.ThrowIfCancellationRequested();
        active = next;
        queue = deadlines;
    }

    private void PublishDue(PublicationTimer timer)
    {
        while (true)
        {
            TimeSpan now;
            lock (pendingChanges)
            {
                // Новая команда уже разбудила worker и может изменить даже завершённое окно.
                if (pendingChanges.Count != 0 || stopReason is not null)
                    return;
                now = clock.Elapsed;
            }

            if (!queue.TryPeek(out var entry, out var deadline))
            {
                timer.Disable();
                buffer = [];
                return;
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
    }

    public async ValueTask DisposeAsync()
    {
        if (catalog is not null)
            catalog.WaveformsChanged -= OnWaveformsChanged;

        Stop(new ObjectDisposedException(nameof(SignalScheduler)));
        await worker;
    }

    private void Stop(Exception reason)
    {
        lock (pendingChanges)
        {
            stopReason ??= reason;
            foreach (var change in pendingChanges)
                change.Completion?.SetException(stopReason);
            pendingChanges.Clear();
            wakeup.Writer.TryComplete();
        }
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
