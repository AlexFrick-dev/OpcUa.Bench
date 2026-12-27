using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Scheduling.SignalSchedulerTests;

/// <summary>
/// Проверяет сроки, фазу и состав пачек при публикации сигналов с разными интервалами передачи.
///
/// Планировщик использует общую сетку времени приложения, передаёт только отсчёты за время подключения
/// получателя и пропускает отсчёты за периоды без получателей. При смене типа данных создаётся новый сигнал
/// с другим идентификатором, а публикации остаются на общей временной сетке.
/// </summary>
public sealed class PublicationTimingTests : SchedulerTestBase
{
    // Проверяет повторную публикацию сигнала по его интервалу передачи.
    [Fact]
    public async Task SignalIsPublishedRepeatedly()
    {
        var time = new FakeTimeProvider();
        var waveform = CreateWaveformFromDefinition(signal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time), catalogStub);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);

        time.Advance(TimeSpan.FromMilliseconds(SubmitIntervalMs));
        Assert.Equal((waveform.SignalId, SamplesPerWindow), await sinkMock.ReadBatchAsync());

        time.Advance(TimeSpan.FromMilliseconds(SubmitIntervalMs));
        Assert.Equal((waveform.SignalId, SamplesPerWindow), await sinkMock.ReadBatchAsync());

        await scheduler.SetSignalsAsync(sinkMock, [], default);
        Assert.Equal(2, sinkMock.BatchCount);
    }

    // Проверяет независимые расписания сигналов с разными интервалами передачи.
    [Fact]
    public async Task SignalsWithDifferentSubmitIntervalsArePublishedOnTheirOwnSchedules()
    {
        var time = new FakeTimeProvider();
        var waveform = CreateWaveformFromDefinition(signal);
        var secondSignal = CreateSecondSignal(signal.SubmitInterval * 2);
        var secondWaveform = CreateWaveformFromDefinition(secondSignal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform, secondWaveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time),
            catalogStub);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(firstSinkMock, [waveform.SignalId], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [secondWaveform.SignalId], default);

        for (int window = 1; window <= 4; window++)
        {
            time.Advance(signal.SubmitInterval);
            var elapsed = signal.SubmitInterval * window;
            Assert.Equal((waveform.SignalId, SamplesPerWindow, elapsed), await firstSinkMock.ReadSubmitAsync());
            if (window % 2 == 0)
                Assert.Equal((secondWaveform.SignalId, SamplesPerWindow * 2, elapsed),
                    await secondSinkMock.ReadSubmitAsync());
        }

        await scheduler.SetSignalsAsync(firstSinkMock, [], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);
        Assert.Equal(4, firstSinkMock.BatchCount);
        Assert.Equal(2, secondSinkMock.BatchCount);
    }

    // Проверяет общую сетку времени для сигналов, подключённых в разные моменты.
    [Fact]
    public async Task SignalsAddedAtDifferentTimesShareApplicationTimeline()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var waveform = CreateWaveformFromDefinition(signal);
        var secondSignal = CreateSecondSignal(signal.SubmitInterval);
        var secondWaveform = CreateWaveformFromDefinition(secondSignal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform, secondWaveform);
        var clock = new PublicationClock(timeFake);
        var firstSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);

        timeFake.SetUtcNow(start.AddMilliseconds(7));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), clock, catalogStub);
        timeFake.SetUtcNow(start.AddMilliseconds(15));
        await scheduler.SetSignalsAsync(firstSinkMock, [waveform.SignalId], default);
        timeFake.SetUtcNow(start.AddMilliseconds(35));
        await scheduler.SetSignalsAsync(secondSinkMock, [secondWaveform.SignalId], default);

        // Дожидаемся обеих первых передач, не проверяя состав неполных пачек.
        timeFake.SetUtcNow(start.AddMilliseconds(50));
        Assert.Equal(signal.SubmitInterval, (await firstSinkMock.ReadSubmitAsync()).Elapsed);
        Assert.Equal(signal.SubmitInterval, (await secondSinkMock.ReadSubmitAsync()).Elapsed);

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        var firstBatch = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var secondBatch = await secondSinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(waveform.SignalId, firstBatch.SignalId);
        Assert.Equal(secondWaveform.SignalId, secondBatch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(100), firstBatch.Elapsed);
        Assert.Equal(TimeSpan.FromMilliseconds(100), secondBatch.Elapsed);
        AssertWindowSamples(start, firstBatch.Samples, windowIndex: 1);
        AssertWindowSamples(start, secondBatch.Samples, windowIndex: 1);
    }

    // Проверяет, что после подключения внутри окна передаются только новые отсчёты.
    [Fact]
    public async Task SignalAddedMidWindowPublishesOnlySamplesFromConnectionTimeToWindowEnd()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var waveform = CreateWaveformFromDefinition(signal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        var sinkMock = new SampleBatchSinkMock(timeFake);

        timeFake.SetUtcNow(start.AddMilliseconds(75));
        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        var batch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(waveform.SignalId, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(100), batch.Elapsed);
        Assert.Equal(2, batch.Samples.Length);
        Assert.Equal(start.AddMilliseconds(80), batch.Samples[0].SourceTimestamp);
        Assert.Equal(8, batch.Samples[0].Value.AsDouble(), 8);
        Assert.Equal(start.AddMilliseconds(90), batch.Samples[1].SourceTimestamp);
        Assert.Equal(9, batch.Samples[1].Value.AsDouble(), 8);

        await scheduler.SetSignalsAsync(sinkMock, [], default);
        Assert.Equal(1, sinkMock.BatchCount);
    }

    // Проверяет продолжение общей временной сетки после замены сигнала другим типом данных.
    [Fact]
    public async Task SignalReaddedWithNewDataTypeSkipsSamplesFromDisconnectedInterval()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var intSignal = new SignalDefinition(Guid.NewGuid(), signal.Name, signal.Grid, signal.SubmitInterval,
            new ManualSourceDefinition(signal.Grid.Period, [SignalValue.From(42)]));
        var doubleSignal = signal;
        var controlSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(125));
        var intWaveform = CreateWaveformFromDefinition(intSignal);
        var doubleWaveform = CreateWaveformFromDefinition(doubleSignal);
        var controlWaveform = CreateWaveformFromDefinition(controlSignal);
        var catalogStub = new SignalCatalogSchedulerStub(intWaveform, doubleWaveform, controlWaveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var controlSinkMock = new SampleBatchSinkMock(timeFake);

        await scheduler.SetSignalsAsync(sinkMock, [intWaveform.SignalId], default);
        await scheduler.SetSignalsAsync(controlSinkMock, [controlWaveform.SignalId], default);

        timeFake.SetUtcNow(start.AddMilliseconds(50));
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(intWaveform.SignalId, first.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(50), first.Elapsed);
        Assert.Equal(SamplesPerWindow, first.Samples.Length);
        Assert.All(first.Samples, (sample, i) =>
        {
            Assert.Equal(start.AddMilliseconds(i * 10), sample.SourceTimestamp);
            Assert.Equal(42, sample.Value.AsInt32());
        });

        timeFake.SetUtcNow(start.AddMilliseconds(75));
        await scheduler.SetSignalsAsync(sinkMock, [], default);

        // Контрольная публикация подтверждает, что планировщик прошёл срок 100 мс.
        timeFake.SetUtcNow(start.AddMilliseconds(125));
        await controlSinkMock.ReadSubmitAsync();
        Assert.Equal(1, sinkMock.BatchCount);

        timeFake.SetUtcNow(start.AddMilliseconds(135));
        await scheduler.SetSignalsAsync(sinkMock, [doubleWaveform.SignalId], default);

        timeFake.SetUtcNow(start.AddMilliseconds(150));
        var resumed = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(doubleWaveform.SignalId, resumed.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(150), resumed.Elapsed);
        var sample = Assert.Single(resumed.Samples);
        Assert.Equal(start.AddMilliseconds(140), sample.SourceTimestamp);
        Assert.Equal(4, sample.Value.AsDouble(), 8);

        timeFake.SetUtcNow(start.AddMilliseconds(200));
        var full = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(doubleWaveform.SignalId, full.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(200), full.Elapsed);
        Assert.Equal(SamplesPerWindow, full.Samples.Length);
        Assert.All(full.Samples, (item, i) =>
        {
            Assert.Equal(start.AddMilliseconds(150 + i * 10), item.SourceTimestamp);
            Assert.Equal(5 + i, item.Value.AsDouble(), 8);
        });

        await scheduler.SetSignalsAsync(sinkMock, [], default);
        Assert.Equal(3, sinkMock.BatchCount);
    }

    // Проверяет, что первое пробуждение передаёт только отсчёты из завершённых окон.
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
        var waveform = CreateWaveformFromDefinition(signal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time),
            catalogStub);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);

        time.Advance(TimeSpan.FromMilliseconds(elapsedMs));
        Assert.Equal((waveform.SignalId, completedWindows * SamplesPerWindow), await sinkMock.ReadBatchAsync());

        await scheduler.SetSignalsAsync(sinkMock, [], default);
        Assert.Equal(1, sinkMock.BatchCount);
    }
}
