using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// При шаге отсчётов 10 мс планировщик публикует каждые 50 мс одну пачку из 5 отсчётов.
/// При опоздании он объединяет в одну пачку отсчёты только из завершённых окон.
/// Например, при первом пробуждении через 130 мс планировщик передаёт 10 отсчётов за один вызов.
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
        var sink = new Sink();

        await scheduler.ApplyAsync([new SignalPublication(signal, [sink])], default);

        time.Advance(TimeSpan.FromMilliseconds(SubmitIntervalMs));
        Assert.Equal((signal.Id, SamplesPerWindow), await sink.ReadBatchAsync());

        time.Advance(TimeSpan.FromMilliseconds(SubmitIntervalMs));
        Assert.Equal((signal.Id, SamplesPerWindow), await sink.ReadBatchAsync());

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(2, sink.BatchCount);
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
        var sink = new Sink();

        await scheduler.ApplyAsync([new SignalPublication(signal, [sink])], default);

        time.Advance(TimeSpan.FromMilliseconds(elapsedMs));
        Assert.Equal((signal.Id, completedWindows * SamplesPerWindow), await sink.ReadBatchAsync());

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, sink.BatchCount);
    }

    private sealed class Sink : ISampleBatchSink
    {
        private readonly Channel<(Guid SignalId, int Count)> batches = Channel.CreateUnbounded<(Guid, int)>();
        private int batchCount;

        public int BatchCount => Volatile.Read(ref batchCount);

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            Interlocked.Increment(ref batchCount);
            batches.Writer.TryWrite((signalId, samples.Length));
        }

        public Task<(Guid SignalId, int Count)> ReadBatchAsync()
            => batches.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
