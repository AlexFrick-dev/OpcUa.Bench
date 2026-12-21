using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

public class SignalScheduleTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

    private static SignalSchedule Schedule(int step = 10, int interval = 50)
    {
        var signal = new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Ток"),
            new SignalGrid(TimeSpan.FromMilliseconds(step * 10), TimeSpan.FromMilliseconds(step)),
            TimeSpan.FromMilliseconds(interval), new SawSourceDefinition(5, 5));
        var clock = new PublicationClock(new TestTime());
        return new SignalSchedule(signal, new SampleSourceFactory(), clock, TimeSpan.Zero);
    }

    [Fact]
    public void LateWakeupCombinesOnlyCompleteWindowsAndPreservesPhase()
    {
        var schedule = Schedule();
        var sink = new Sink();
        var buffer = new SignalSample[20];

        Assert.Equal(0, schedule.SubmitDue(TimeSpan.FromMilliseconds(49), buffer, sink));
        Assert.Equal(10, schedule.SubmitDue(TimeSpan.FromMilliseconds(123), buffer, sink));
        Assert.Equal(TimeSpan.FromMilliseconds(150), schedule.NextDeadline);
        Assert.Equal(0, schedule.SubmitDue(TimeSpan.FromMilliseconds(149), buffer, sink));
        Assert.Equal(5, schedule.SubmitDue(TimeSpan.FromMilliseconds(150), buffer, sink));
        Assert.Equal(TimeSpan.FromMilliseconds(200), schedule.NextDeadline);

        Assert.Equal(15, sink.Samples.Count);
        for (int i = 0; i < sink.Samples.Count; i++)
        {
            Assert.Equal(Start.AddMilliseconds(i * 10), sink.Samples[i].SourceTimestamp);
            Assert.Equal(i % 10, sink.Samples[i].Value.AsDouble(), 8);
        }
    }

    [Theory]
    [InlineData(3, 7, 3, 2)]
    [InlineData(10, 5, 1, 0)]
    [InlineData(10, 10, 1, 1)]
    public void WindowEndIsExclusive(int step, int interval, int first, int second)
    {
        var schedule = Schedule(step, interval);
        var sink = new Sink();
        var buffer = new SignalSample[10];
        Assert.Equal(first, schedule.SubmitDue(TimeSpan.FromMilliseconds(interval), buffer, sink));
        Assert.Equal(second, schedule.SubmitDue(TimeSpan.FromMilliseconds(2 * interval), buffer, sink));
        Assert.Equal(TimeSpan.FromMilliseconds(((first + second) * step / interval + 1) * interval),
            schedule.NextDeadline);
    }

    [Fact]
    public void SmallBufferPreservesBacklogWithoutDuplicates()
    {
        var schedule = Schedule();
        var sink = new Sink();
        var buffer = new SignalSample[4];
        var elapsed = TimeSpan.FromMilliseconds(100);
        Assert.Equal(4, schedule.SubmitDue(elapsed, buffer, sink));
        Assert.Equal(TimeSpan.FromMilliseconds(50), schedule.NextDeadline);
        Assert.Equal(4, schedule.SubmitDue(elapsed, buffer, sink));
        Assert.Equal(2, schedule.SubmitDue(elapsed, buffer, sink));
        Assert.Equal(0, schedule.SubmitDue(elapsed, buffer, sink));
        Assert.Equal(Enumerable.Range(0, 10).Select(i => Start.AddMilliseconds(i * 10)),
            sink.Samples.Select(sample => sample.SourceTimestamp));
    }

    [Fact]
    public void MonthOfMillisecondSamplesCanBeCountedWithoutGeneratingThem()
    {
        var schedule = Schedule(step: 1);
        var elapsed = TimeSpan.FromDays(30) + TimeSpan.FromMilliseconds(49);
        Assert.Equal(2_592_000_000L, schedule.GetPendingCount(elapsed));
        Assert.Equal(8, schedule.SubmitDue(elapsed, new SignalSample[8], new Sink()));
        Assert.Equal(2_591_999_992L, schedule.GetPendingCount(elapsed));
    }

    [Fact]
    public void UtcCorrectionDoesNotMoveThePublicationClock()
    {
        var time = new TestTime();
        var clock = new PublicationClock(time);
        time.Utc = Start.AddSeconds(-2);
        time.Timestamp = TimeSpan.FromMilliseconds(123).Ticks;
        Assert.Equal(Start, clock.GetTimestamp(TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromMilliseconds(123), clock.Elapsed);
    }

    private sealed class TestTime : TimeProvider
    {
        public DateTimeOffset Utc { get; set; } = Start;
        public long Timestamp { get; set; }
        public override DateTimeOffset GetUtcNow() => Utc;
        public override long GetTimestamp() => Timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    private sealed class Sink : ISampleBatchSink
    {
        public List<SignalSample> Samples { get; } = [];

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            Assert.False(samples.IsEmpty);
            Samples.AddRange(samples);
        }
    }
}
