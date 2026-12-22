using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// При смене формы сигнала планировщик сохраняет фазу и срок передачи.
/// В одной пачке каждый отсчёт вычисляется по форме, действовавшей в момент его SourceTimestamp.
/// Отсчёт на границе изменения уже использует новую форму.
/// При нескольких изменениях за окно пачка учитывает и промежуточные формы.
/// </summary>
public sealed class ShapeChangeTests : SchedulerTestBase
{
    private readonly FakeTimeProvider timeFake = new();
    private readonly DateTimeOffset start;
    private readonly SampleBatchSinkMock sinkMock;

    public ShapeChangeTests()
    {
        start = timeFake.GetUtcNow();
        sinkMock = new SampleBatchSinkMock(timeFake);
    }

    [Fact]
    public async Task ShapeChangeMidWindowPreservesPhaseAndPublishesOneBatchOnSchedule()
    {
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        SetTime(75);
        await scheduler.ApplyAsync([new SignalPublication(WithOffset(signal, 15), [sinkMock])], default);
        Assert.Equal(1, sinkMock.BatchCount);

        SetTime(100);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 100, [5, 6, 7, 18, 19]);

        SetTime(150);
        var third = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, third.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(150), third.Elapsed);
        AssertWindowSamples(start + signal.Grid.Period, third.Samples, windowIndex: 0, valueOffset: 10);
        Assert.Equal(3, sinkMock.BatchCount);
    }

    [Fact]
    public async Task SampleAtApplyTimeUsesNewShape()
    {
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        SetTime(70);
        await scheduler.ApplyAsync([new SignalPublication(WithOffset(signal, 15), [sinkMock])], default);

        SetTime(100);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 100, [5, 6, 17, 18, 19]);
    }

    [Fact]
    public async Task MultipleShapeChangesInOneWindowPreserveIntermediateValues()
    {
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        SetTime(65);
        await scheduler.ApplyAsync([new SignalPublication(WithOffset(signal, 15), [sinkMock])], default);
        SetTime(85);
        await scheduler.ApplyAsync([new SignalPublication(WithOffset(signal, 25), [sinkMock])], default);

        SetTime(100);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 100, [5, 6, 17, 18, 29]);
    }

    private void SetTime(int elapsedMs) => timeFake.SetUtcNow(start.AddMilliseconds(elapsedMs));

    private static SignalDefinition WithOffset(SignalDefinition original, double offset) =>
        new(original.Id, original.Name, original.Grid, original.SubmitInterval,
            new SawSourceDefinition(Amplitude: 5, Offset: offset));

    private async Task PublishFirstWindowAsync(ISignalScheduler scheduler)
    {
        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);
        SetTime(50);
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.SubmitInterval, first.Elapsed);
        AssertWindowSamples(start, first.Samples, windowIndex: 0);
    }

    private async Task AssertSecondBatchAsync(SampleBatchSinkMock receiverMock, Guid signalId,
        int elapsedMs, double[] expectedValues)
    {
        var batch = await receiverMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signalId, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(elapsedMs), batch.Elapsed);
        Assert.Equal(expectedValues.Length, batch.Samples.Length);
        Assert.All(batch.Samples, (sample, i) =>
        {
            Assert.Equal(start.AddMilliseconds(50 + i * 10), sample.SourceTimestamp);
            Assert.Equal(expectedValues[i], sample.Value.AsDouble(), 8);
        });
        Assert.Equal(2, receiverMock.BatchCount);
    }
}
