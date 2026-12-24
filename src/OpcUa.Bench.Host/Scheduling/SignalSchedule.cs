using System.Collections.Immutable;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Позиция одного сигнала в расписании. Используется последовательно планировщиком.</summary>
public sealed class SignalSchedule
{
    private readonly SignalWaveform signal;
    private readonly PublicationClock clock;
    // Левая граница ещё не переданной части сигнала в тиках от запуска приложения.
    private long position;
    private ImmutableList<(long From, long Step, ISampleSource Source)> grids;
    private ImmutableList<(long From, long Interval)> intervals;

    public SignalSchedule(SignalDefinition signal, ISampleSourceFactory sources,
        PublicationClock clock, TimeSpan connectedAt)
        : this(signal.ToWaveform(), sources.Create(signal), clock, connectedAt)
    {
    }

    internal SignalSchedule(SignalWaveform waveform, ISampleSourceFactory sources,
        PublicationClock clock, TimeSpan connectedAt)
        : this(waveform, sources.Create(waveform), clock, connectedAt)
    {
    }

    private SignalSchedule(SignalWaveform signal, ISampleSource source, PublicationClock clock, TimeSpan connectedAt)
    {
        this.signal = signal;
        this.clock = clock;
        position = connectedAt.Ticks;
        grids = [(position, signal.Grid.SampleStep.Ticks, source)];
        intervals = [(0, signal.SubmitInterval.Ticks)];
    }

    private SignalSchedule(SignalSchedule current, SignalWaveform updated)
    {
        signal = updated;
        clock = current.clock;
        position = current.position;
        grids = current.grids;
        intervals = current.intervals;
    }

    internal SignalSchedule WithDefinition(SignalDefinition updated, ISampleSourceFactory sources, TimeSpan receivedAt)
        => WithWaveform(updated.ToWaveform(), receivedAt, () => sources.Create(updated));

    internal SignalSchedule WithWaveform(SignalWaveform updated, ISampleSourceFactory sources, TimeSpan receivedAt)
        => WithWaveform(updated, receivedAt, () => sources.Create(updated));

    private SignalSchedule WithWaveform(
        SignalWaveform updated, TimeSpan receivedAt, Func<ISampleSource> createSource)
    {
        bool changeSamples = updated.Source != signal.Source || updated.Grid != signal.Grid;
        bool changeInterval = updated.SubmitInterval != signal.SubmitInterval;
        if (updated.DataType != signal.DataType || (!changeSamples && !changeInterval))
            return this;

        // До принятия всего пакета действующее расписание остаётся прежним.
        var next = new SignalSchedule(this, updated);
        if (changeSamples)
            next.grids = grids.Add((receivedAt.Ticks, updated.Grid.SampleStep.Ticks, createSource()));

        if (changeInterval)
        {
            // Все изменения одного окна вступают в силу на одной границе.
            long boundary = WindowEnd(receivedAt.Ticks);
            var change = (boundary, updated.SubmitInterval.Ticks);
            next.intervals = intervals[^1].From == boundary
                ? intervals.SetItem(intervals.Count - 1, change)
                : intervals.Add(change);
        }
        return next;
    }

    private int IntervalIndexAt(long ticks)
    {
        int i = intervals.Count - 1;
        while (i > 0 && ticks < intervals[i].From)
            i--;
        return i;
    }

    private long WindowEnd(long ticks)
    {
        long interval = intervals[IntervalIndexAt(ticks)].Interval;
        return checked((ticks / interval + 1) * interval);
    }

    private long LastCompletedWindowEnd(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        var (from, interval) = intervals[IntervalIndexAt(elapsed.Ticks)];
        // До первой передачи по новой сетке завершено только предыдущее окно.
        return Math.Max(from, elapsed.Ticks / interval * interval);
    }

    private static long FirstIndexAtOrAfter(long ticks, long step) =>
        ticks == 0 ? 0 : (ticks - 1) / step + 1;

    // Обе границы округляем вверх. Индексы отсчитываются от запуска приложения.
    private (long First, long End) SampleRange(int i, long end)
    {
        var (from, step, _) = grids[i];
        if (i + 1 < grids.Count)
            end = Math.Min(end, grids[i + 1].From);
        return (FirstIndexAtOrAfter(Math.Max(position, from), step), FirstIndexAtOrAfter(end, step));
    }

    /// <summary>Конец окна следующего отсчёта относительно запуска приложения.</summary>
    public TimeSpan NextDeadline
    {
        get
        {
            for (int i = 0; i < grids.Count; i++)
            {
                var (first, end) = SampleRange(i, long.MaxValue);
                if (first < end)
                    return TimeSpan.FromTicks(WindowEnd(checked(first * grids[i].Step)));
            }
            throw new OverflowException("В диапазоне TimeSpan нет следующего отсчёта.");
        }
    }

    /// <summary>Количество ещё не переданных отсчётов во всех завершённых окнах.</summary>
    public long GetPendingCount(TimeSpan elapsed)
    {
        long end = LastCompletedWindowEnd(elapsed);
        long count = 0;
        for (int i = 0; i < grids.Count && grids[i].From < end; i++)
        {
            var (first, limit) = SampleRange(i, end);
            count += Math.Max(0, limit - first);
        }
        return count;
    }

    /// <summary>
    /// Объединяет завершённые окна в одну пачку. Если буфер заполнен, остаток доступен
    /// при следующем вызове с тем же elapsed. Возвращает число переданных отсчётов.
    /// </summary>
    public int SubmitDue(TimeSpan elapsed, Span<SignalSample> buffer, ISampleBatchSink destination)
    {
        ArgumentOutOfRangeException.ThrowIfZero(buffer.Length, nameof(buffer));
        long end = LastCompletedWindowEnd(elapsed);
        int count = 0;
        long resumeAt = end;
        for (int i = 0; i < grids.Count && grids[i].From < end; i++)
        {
            var (_, step, source) = grids[i];
            var (first, limit) = SampleRange(i, end);
            if (first >= limit)
                continue;

            long stop = first + Math.Min(limit - first, buffer.Length - count);
            for (long index = first; index < stop; index++)
            {
                var timestamp = clock.GetTimestamp(TimeSpan.FromTicks(index * step));
                buffer[count++] = new SignalSample(timestamp, source.GetValue(index));
            }
            if (stop < limit)
            {
                resumeAt = stop * step;
                break;
            }
        }
        if (count == 0)
            return 0;

        destination.Submit(signal.SignalId, buffer[..count]);
        position = resumeAt;
        while (grids.Count > 1 && grids[1].From <= position)
            grids = grids.RemoveAt(0);
        if (intervals.Count > 1)
            intervals = intervals.RemoveRange(0, IntervalIndexAt(position));
        return count;
    }
}
