using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// Планировщик публикует каждый сигнал по его расписанию. При шаге отсчётов 10 мс
/// первый сигнал передаётся по 5 отсчётов каждые 50 мс, второй — по 10 каждые 100 мс.
/// В 100 и 200 мс планировщик передаёт оба сигнала.
/// Если одинаковые сигналы подключены в 15 и 35 мс от запуска приложения, в 100 мс
/// планировщик передаёт для обоих одинаковые метки и значения за полное окно [50, 100) мс.
/// Если новый сигнал подключён в 75 мс, в первую пачку в 100 мс входят только отсчёты за 80 и 90 мс.
/// При опоздании планировщик объединяет в одну пачку отсчёты только из завершённых окон.
/// Например, при первом пробуждении через 130 мс он передаёт 10 отсчётов первого сигнала за один вызов.
/// </summary>
public sealed class PublicationTimingTests : SchedulerTestBase
{
    [Fact]
    public async Task SignalIsPublishedRepeatedly()
    {
        var time = new FakeTimeProvider();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));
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
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));
        var secondSignal = CreateSecondSignal(signal.SubmitInterval * 2);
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

    [Fact]
    public async Task SignalsAddedAtDifferentTimesShareApplicationTimeline()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var clock = new PublicationClock(timeFake);
        var firstSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSignal = CreateSecondSignal(signal.SubmitInterval);

        timeFake.SetUtcNow(start.AddMilliseconds(7));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), clock);
        timeFake.SetUtcNow(start.AddMilliseconds(15));
        await scheduler.ApplyAsync([new SignalPublication(signal, [firstSinkMock])], default);
        timeFake.SetUtcNow(start.AddMilliseconds(35));
        await scheduler.ApplyAsync([new SignalPublication(secondSignal, [secondSinkMock])], default);

        // Дожидаемся обеих первых передач, не проверяя состав неполных пачек.
        timeFake.SetUtcNow(start.AddMilliseconds(50));
        Assert.Equal(signal.SubmitInterval, (await firstSinkMock.ReadSubmitAsync()).Elapsed);
        Assert.Equal(signal.SubmitInterval, (await secondSinkMock.ReadSubmitAsync()).Elapsed);

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        var firstBatch = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var secondBatch = await secondSinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, firstBatch.SignalId);
        Assert.Equal(secondSignal.Id, secondBatch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(100), firstBatch.Elapsed);
        Assert.Equal(TimeSpan.FromMilliseconds(100), secondBatch.Elapsed);
        AssertWindowSamples(start, firstBatch.Samples, windowIndex: 1);
        AssertWindowSamples(start, secondBatch.Samples, windowIndex: 1);
    }

    [Fact]
    public async Task SignalAddedMidWindowPublishesOnlySamplesFromConnectionTimeToWindowEnd()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        var sinkMock = new SampleBatchSinkMock(timeFake);

        timeFake.SetUtcNow(start.AddMilliseconds(75));
        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        var batch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(100), batch.Elapsed);
        Assert.Equal(2, batch.Samples.Length);
        Assert.Equal(start.AddMilliseconds(80), batch.Samples[0].SourceTimestamp);
        Assert.Equal(8, batch.Samples[0].Value.AsDouble(), 8);
        Assert.Equal(start.AddMilliseconds(90), batch.Samples[1].SourceTimestamp);
        Assert.Equal(9, batch.Samples[1].Value.AsDouble(), 8);

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, sinkMock.BatchCount);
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
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);

        time.Advance(TimeSpan.FromMilliseconds(elapsedMs));
        Assert.Equal((signal.Id, completedWindows * SamplesPerWindow), await sinkMock.ReadBatchAsync());

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, sinkMock.BatchCount);
    }
}
