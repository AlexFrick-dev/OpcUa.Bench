using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// При изменении шага планировщик сохраняет отсчёты до входа в ApplyAsync.
/// С момента вызова действует новая сетка с началом в момент запуска приложения.
/// При смене периода фаза по обе стороны границы отсчитывается от запуска приложения.
/// </summary>
public sealed class TimingChangeTests : SchedulerTestBase
{
    private readonly FakeTimeProvider timeFake = new();
    private readonly DateTimeOffset start;
    private readonly SampleBatchSinkMock sinkMock;

    public TimingChangeTests()
    {
        start = timeFake.GetUtcNow();
        sinkMock = new SampleBatchSinkMock(timeFake);
    }

    [Fact]
    public async Task SampleStepChangeSwitchesGridsAtApplyTime()
    {
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        var grid = new SignalGrid(signal.Grid.Period, TimeSpan.FromMilliseconds(20));
        await ChangeTimingAsync(scheduler, atMs: 75, grid);

        await AssertBatchAsync(100, (50, 5), (60, 6), (70, 7), (80, 8));
        await AssertBatchAsync(150, (100, 0), (120, 2), (140, 4));
        Assert.Equal(3, sinkMock.BatchCount);
    }

    [Fact]
    public async Task PeriodChangeUsesApplicationStartForBothPhases()
    {
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        var grid = new SignalGrid(TimeSpan.FromMilliseconds(200), signal.Grid.SampleStep);
        await ChangeTimingAsync(scheduler, atMs: 75, grid);

        await AssertBatchAsync(100, (50, 5), (60, 6), (70, 7), (80, 4), (90, 4.5));
        await AssertBatchAsync(150, (100, 5), (110, 5.5), (120, 6), (130, 6.5), (140, 7));
        await AssertBatchAsync(200, (150, 7.5), (160, 8), (170, 8.5), (180, 9), (190, 9.5));
        await AssertBatchAsync(250, (200, 0), (210, 0.5), (220, 1), (230, 1.5), (240, 2));
        Assert.Equal(5, sinkMock.BatchCount);
    }

    private async Task PublishFirstWindowAsync(ISignalScheduler scheduler)
    {
        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);
        await AssertBatchAsync(50, (0, 0), (10, 1), (20, 2), (30, 3), (40, 4));
    }

    private async Task ChangeTimingAsync(ISignalScheduler scheduler, int atMs, SignalGrid grid)
    {
        var updated = new SignalDefinition(signal.Id, signal.Name, grid, signal.SubmitInterval, signal.Source);
        timeFake.SetUtcNow(start.AddMilliseconds(atMs));
        await scheduler.ApplyAsync([new SignalPublication(updated, [sinkMock])], default);
        Assert.Equal(1, sinkMock.BatchCount);
    }

    private async Task AssertBatchAsync(int atMs, params (int TimestampMs, double Value)[] expected)
    {
        timeFake.SetUtcNow(start.AddMilliseconds(atMs));
        var batch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(atMs), batch.Elapsed);
        Assert.Equal(expected.Length, batch.Samples.Length);
        Assert.All(batch.Samples, (sample, i) =>
        {
            Assert.Equal(start.AddMilliseconds(expected[i].TimestampMs), sample.SourceTimestamp);
            Assert.Equal(expected[i].Value, sample.Value.AsDouble(), 8);
        });
    }
}
