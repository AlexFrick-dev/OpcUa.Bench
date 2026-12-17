using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// Планировщик публикует каждый сигнал по его расписанию. При шаге отсчётов 10 мс
/// первый сигнал передаётся по 5 отсчётов каждые 50 мс, второй — по 10 каждые 100 мс.
/// В 100 и 200 мс планировщик передаёт оба сигнала.
/// При опоздании планировщик объединяет в одну пачку отсчёты только из завершённых окон.
/// Например, при первом пробуждении через 130 мс он передаёт 10 отсчётов первого сигнала за один вызов.
/// </summary>
public sealed class SignalSchedulerTests
{
    private const int SubmitIntervalMs = 50;
    private const int SampleStepMs = 10;
    private const int SamplesPerWindow = SubmitIntervalMs / SampleStepMs;

    private readonly SignalDefinition signal = new(Guid.NewGuid(), SignalName.Parse("Ток"),
        new SignalGrid(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(SampleStepMs)),
        TimeSpan.FromMilliseconds(SubmitIntervalMs), new SawSourceDefinition(Amplitude: 5, Offset: 5));

    [Fact]
    public async Task SignalIsPublishedRepeatedly()
    {
        var time = new FakeTimeProvider();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);

        time.Advance(TimeSpan.FromMilliseconds(SubmitIntervalMs));
        Assert.Equal((signal.Id, SamplesPerWindow), await sinkMock.ReadBatchAsync());

        time.Advance(TimeSpan.FromMilliseconds(SubmitIntervalMs));
        Assert.Equal((signal.Id, SamplesPerWindow), await sinkMock.ReadBatchAsync());

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(2, sinkMock.BatchCount);
    }

    [Fact]
    public async Task SignalsWithDifferentSubmitIntervalsArePublishedOnTheirOwnSchedules()
    {
        var time = new FakeTimeProvider();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var secondSignal = new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Напряжение"),
            signal.Grid, signal.SubmitInterval * 2, signal.Source);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, [firstSinkMock]),
            new SignalPublication(secondSignal, [secondSinkMock])
        ], default);

        for (int window = 1; window <= 4; window++)
        {
            time.Advance(signal.SubmitInterval);
            var elapsed = signal.SubmitInterval * window;
            Assert.Equal((signal.Id, SamplesPerWindow, elapsed), await firstSinkMock.ReadSubmitAsync());
            if (window % 2 == 0)
                Assert.Equal((secondSignal.Id, SamplesPerWindow * 2, elapsed), await secondSinkMock.ReadSubmitAsync());
        }

        await scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [])
        ], default);
        Assert.Equal(4, firstSinkMock.BatchCount);
        Assert.Equal(2, secondSinkMock.BatchCount);
    }

    [Theory]
    [InlineData(50, 1)]
    [InlineData(99, 1)]
    [InlineData(100, 2)]
    [InlineData(130, 2)]
    [InlineData(149, 2)]
    [InlineData(150, 3)]
    public async Task FirstWakeupPublishesOnlyCompletedWindowsInOneBatch(int elapsedMs, int completedWindows)
    {
        var time = new FakeTimeProvider();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);

        time.Advance(TimeSpan.FromMilliseconds(elapsedMs));
        Assert.Equal((signal.Id, completedWindows * SamplesPerWindow), await sinkMock.ReadBatchAsync());

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, sinkMock.BatchCount);
    }

    private sealed class SampleBatchSinkMock(TimeProvider time) : ISampleBatchSink
    {
        private readonly long start = time.GetTimestamp();
        private readonly Channel<(Guid SignalId, int Count, TimeSpan Elapsed)> submitCalls =
            Channel.CreateUnbounded<(Guid, int, TimeSpan)>();
        private int batchCount;

        public int BatchCount => Volatile.Read(ref batchCount);

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            Interlocked.Increment(ref batchCount);
            submitCalls.Writer.TryWrite((signalId, samples.Length, time.GetElapsedTime(start)));
        }

        public async Task<(Guid SignalId, int Count)> ReadBatchAsync()
        {
            var (signalId, count, _) = await ReadSubmitAsync();
            return (signalId, count);
        }

        public Task<(Guid SignalId, int Count, TimeSpan Elapsed)> ReadSubmitAsync()
            => submitCalls.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
