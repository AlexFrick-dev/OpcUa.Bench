using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Позиция одного сигнала в расписании. Используется последовательно планировщиком.</summary>
public sealed class SignalSchedule(SignalDefinition signal, ISampleSourceFactory sources,
    PublicationClock clock, TimeSpan connectedAt)
{
    private readonly ISampleSource source = sources.Create(signal);
    private readonly long step = signal.Grid.SampleStep.Ticks;
    private readonly long interval = signal.SubmitInterval.Ticks;
    private long nextIndex = FirstIndexAtOrAfter(connectedAt.Ticks, signal.Grid.SampleStep.Ticks);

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

        for (int i = 0; i < count; i++)
        {
            long index = nextIndex + i;
            var timestamp = clock.GetTimestamp(TimeSpan.FromTicks(index * step));
            buffer[i] = new SignalSample(timestamp, source.GetValue(index));
        }

        destination.Submit(signal.Id, buffer[..count]);
        nextIndex += count;
        return count;
    }
}
