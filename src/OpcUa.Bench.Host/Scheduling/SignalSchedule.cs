using System.Collections.Immutable;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Позиция одного сигнала в расписании. Используется последовательно планировщиком.</summary>
public sealed class SignalSchedule
{
    private readonly SignalDefinition signal;
    private readonly PublicationClock clock;
    private readonly long step;
    private readonly long interval;
    private long nextIndex;
    private ISampleSource source;
    private ImmutableQueue<(long FirstIndex, ISampleSource Source)> changes = [];

    public SignalSchedule(SignalDefinition signal, ISampleSourceFactory sources,
        PublicationClock clock, TimeSpan connectedAt)
        : this(signal, clock, sources.Create(signal), FirstIndexAtOrAfter(connectedAt.Ticks, signal.Grid.SampleStep.Ticks))
    {
    }

    private SignalSchedule(SignalDefinition signal, PublicationClock clock, ISampleSource source, long nextIndex)
    {
        this.signal = signal;
        this.clock = clock;
        this.source = source;
        this.nextIndex = nextIndex;
        step = signal.Grid.SampleStep.Ticks;
        interval = signal.SubmitInterval.Ticks;
    }

    internal SignalSchedule WithShape(SignalDefinition updated, ISampleSourceFactory sources, TimeSpan receivedAt)
    {
        if (updated.Source == signal.Source || updated.DataType != signal.DataType ||
            updated.Grid != signal.Grid || updated.SubmitInterval != signal.SubmitInterval)
            return this;

        // Пока весь пакет не принят, действующее расписание должно остаться прежним.
        long firstIndex = FirstIndexAtOrAfter(receivedAt.Ticks, step);
        return new SignalSchedule(updated, clock, source, nextIndex)
        {
            changes = changes.Enqueue((firstIndex, sources.Create(updated)))
        };
    }

    private static long FirstIndexAtOrAfter(long ticks, long step) =>
        ticks == 0 ? 0 : (ticks - 1) / step + 1;

    /// <summary>Конец окна следующего отсчёта относительно запуска приложения.</summary>
    public TimeSpan NextDeadline => TimeSpan.FromTicks(checked((nextIndex * step / interval + 1) * interval));

    /// <summary>Количество ещё не переданных отсчётов во всех завершённых окнах.</summary>
    public long GetPendingCount(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        long end = elapsed.Ticks / interval * interval;
        // Правая граница открыта. Шаг отсчётов может не делить окно нацело.
        long endIndex = FirstIndexAtOrAfter(end, step);
        return Math.Max(0, endIndex - nextIndex);
    }

    /// <summary>
    /// Объединяет завершённые окна в одну пачку. Если буфер заполнен, остаток доступен
    /// при следующем вызове с тем же elapsed. Возвращает число переданных отсчётов.
    /// </summary>
    public int SubmitDue(TimeSpan elapsed, Span<SignalSample> buffer, ISampleBatchSink destination)
    {
        ArgumentOutOfRangeException.ThrowIfZero(buffer.Length, nameof(buffer));
        int count = (int)Math.Min(GetPendingCount(elapsed), buffer.Length);
        if (count == 0)
            return 0;

        var current = source;
        var pending = changes;
        for (int i = 0; i < count; i++)
        {
            long index = nextIndex + i;
            while (!pending.IsEmpty && pending.Peek().FirstIndex <= index)
            {
                current = pending.Peek().Source;
                pending = pending.Dequeue();
            }
            var timestamp = clock.GetTimestamp(TimeSpan.FromTicks(index * step));
            buffer[i] = new SignalSample(timestamp, current.GetValue(index));
        }

        destination.Submit(signal.Id, buffer[..count]);
        source = current;
        changes = pending;
        nextIndex += count;
        return count;
    }
}
