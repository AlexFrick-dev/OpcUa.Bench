using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// ApplyAsync сохраняет расписание и получателей сигналов, пропущенных в пакете.
/// Пустой пакет, повтор прежней конфигурации и отключение сигнала без расписания
/// сохраняют действующие публикации. При отключении сигнала без расписания источник не создаётся.
/// ApplyAsync отклоняет весь пакет при ошибке создания источника, повторе Signal.Id
/// в пакете или повторе получателя в списке Sinks одного сигнала.
/// Во всех этих случаях прежние расписания и получатели сохраняются.
/// </summary>
public sealed class ApplyBatchTests : SchedulerTestBase
{
    // Повторное назначение того же сигнала не меняет фазу расписания.
    [Fact]
    public async Task ReapplyingSameConfigurationPreservesSchedule()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var waveform = CreateWaveformFromDefinition(signal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time),
            catalogStub);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        time.Advance(signal.SubmitInterval);
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal((waveform.SignalId, waveform.SubmitInterval), (first.SignalId, first.Elapsed));
        AssertWindowSamples(start, first.Samples, windowIndex: 0);

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        Assert.Equal(1, sinkMock.BatchCount);

        time.Advance(halfWindow);
        var second = await sinkMock.ReadSubmitWithSamplesAsync();
        await scheduler.SetSignalsAsync(sinkMock, [], default);

        Assert.Equal(2, sinkMock.BatchCount);
        Assert.Equal((waveform.SignalId, waveform.SubmitInterval * 2), (second.SignalId, second.Elapsed));
        AssertWindowSamples(start, second.Samples, windowIndex: 1);
    }

    // Удаление одной связи оставляет общий сигнал назначенным другому получателю.
    [Fact]
    public async Task ReplacingSinkAssignmentsKeepsSharedSignalSchedule()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var sharedWaveform = CreateWaveformFromDefinition(signal);
        var removedWaveform = CreateWaveformFromDefinition(CreateSecondSignal(signal.SubmitInterval));
        var catalogStub = new SignalCatalogSchedulerStub(sharedWaveform, removedWaveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time),
            catalogStub);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(firstSinkMock,
            [sharedWaveform.SignalId, removedWaveform.SignalId], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [sharedWaveform.SignalId], default);
        time.Advance(sharedWaveform.SubmitInterval);
        var firstBatches = new[]
        {
            await firstSinkMock.ReadSubmitWithSamplesAsync(),
            await firstSinkMock.ReadSubmitWithSamplesAsync()
        };
        var firstSharedBatch = Assert.Single(firstBatches, batch => batch.SignalId == sharedWaveform.SignalId);
        var removedBatch = Assert.Single(firstBatches, batch => batch.SignalId == removedWaveform.SignalId);
        var secondSharedBatch = await secondSinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(sharedWaveform.SubmitInterval, firstSharedBatch.Elapsed);
        Assert.Equal(removedWaveform.SubmitInterval, removedBatch.Elapsed);
        Assert.Equal(sharedWaveform.SignalId, secondSharedBatch.SignalId);
        Assert.Equal(firstSharedBatch.Samples, secondSharedBatch.Samples);
        AssertWindowSamples(start, firstSharedBatch.Samples, windowIndex: 0);

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(firstSinkMock, [sharedWaveform.SignalId], default);

        time.Advance(halfWindow);
        var firstSecondWindow = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var secondSecondWindow = await secondSinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(sharedWaveform.SignalId, firstSecondWindow.SignalId);
        Assert.Equal(sharedWaveform.SignalId, secondSecondWindow.SignalId);
        Assert.Equal(sharedWaveform.SubmitInterval * 2, firstSecondWindow.Elapsed);
        Assert.Equal(firstSecondWindow.Elapsed, secondSecondWindow.Elapsed);
        Assert.Equal(firstSecondWindow.Samples, secondSecondWindow.Samples);
        AssertWindowSamples(start, firstSecondWindow.Samples, windowIndex: 1);
        Assert.Equal(3, firstSinkMock.BatchCount);
        Assert.Equal(2, secondSinkMock.BatchCount);

        await scheduler.SetSignalsAsync(firstSinkMock, [], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);
    }

    // Пустое назначение неподключённого получателя не меняет чужие публикации.
    [Fact]
    public async Task EmptyAssignmentForUnassignedSinkLeavesPublicationsUnchanged()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var firstWaveform = CreateWaveformFromDefinition(signal);
        var secondWaveform = CreateWaveformFromDefinition(CreateSecondSignal(signal.SubmitInterval * 2));
        var catalogStub = new SignalCatalogSchedulerStub(firstWaveform, secondWaveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time),
            catalogStub);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);
        var unassignedSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(firstSinkMock, [firstWaveform.SignalId], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [secondWaveform.SignalId], default);
        time.Advance(firstWaveform.SubmitInterval);
        Assert.Equal((firstWaveform.SignalId, SamplesPerWindow, firstWaveform.SubmitInterval),
            await firstSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(unassignedSinkMock, [], default);
        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);

        time.Advance(halfWindow);
        var firstSecondWindow = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var secondFirstWindow = await secondSinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(firstWaveform.SignalId, firstSecondWindow.SignalId);
        Assert.Equal(firstWaveform.SubmitInterval * 2, firstSecondWindow.Elapsed);
        AssertWindowSamples(start, firstSecondWindow.Samples, windowIndex: 1);
        Assert.Equal(secondWaveform.SignalId, secondFirstWindow.SignalId);
        Assert.Equal(secondWaveform.SubmitInterval, secondFirstWindow.Elapsed);
        AssertWindowSamples(start, secondFirstWindow.Samples, windowIndex: 0,
            samplesPerWindow: SamplesPerWindow * 2);
        Assert.Equal(2, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
    }

    // Неизвестный ID отклоняет замену и сохраняет действующее расписание.
    [Fact]
    public async Task UnknownSignalIdRejectsReplacementAndPreservesSchedule()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var waveform = CreateWaveformFromDefinition(signal);
        var catalogStub = new SignalCatalogSchedulerStub(waveform);
        var factorySpy = new SampleSourceFactorySpy();
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time), catalogStub);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        time.Advance(waveform.SubmitInterval);
        Assert.Equal((waveform.SignalId, SamplesPerWindow, waveform.SubmitInterval),
            await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        var unknownSignalId = Guid.NewGuid();
        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId, unknownSignalId], default));
        Assert.Equal(1, sinkMock.BatchCount);
        Assert.DoesNotContain(factorySpy.CreateCalls, call => call.SignalId == unknownSignalId);

        time.Advance(halfWindow);
        var second = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(waveform.SignalId, second.SignalId);
        Assert.Equal(waveform.SubmitInterval * 2, second.Elapsed);
        AssertWindowSamples(start, second.Samples, windowIndex: 1);
        await scheduler.SetSignalsAsync(sinkMock, [], default);
        Assert.Equal(2, sinkMock.BatchCount);
    }

    // Ошибка создания одного источника отклоняет всю замену набора сигналов.
    [Fact]
    public async Task SourceCreationFailureRejectsEntireReplacementAndPreservesSchedule()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var currentWaveform = CreateWaveformFromDefinition(signal);
        var newWaveform = CreateWaveformFromDefinition(CreateSecondSignal(signal.SubmitInterval * 2));
        var failingWaveform = CreateWaveformFromDefinition(CreateSecondSignal(signal.SubmitInterval * 2));
        var catalogStub = new SignalCatalogSchedulerStub(currentWaveform, newWaveform, failingWaveform);
        var factorySpy = new SampleSourceFactorySpy(failOnCreateFor: failingWaveform.SignalId);
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time), catalogStub);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(sinkMock, [currentWaveform.SignalId], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((currentWaveform.SignalId, SamplesPerWindow, currentWaveform.SubmitInterval),
            await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await Assert.ThrowsAsync<InvalidOperationException>(() => scheduler.SetSignalsAsync(sinkMock,
            [newWaveform.SignalId, failingWaveform.SignalId], default));
        Assert.Contains(factorySpy.CreateCalls,
            call => call.SignalId == newWaveform.SignalId && call.SourceSpy is not null);
        Assert.Contains(factorySpy.CreateCalls,
            call => call.SignalId == failingWaveform.SignalId && call.SourceSpy is null);
        Assert.Equal(1, sinkMock.BatchCount);

        time.Advance(halfWindow);
        var second = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(currentWaveform.SignalId, second.SignalId);
        Assert.Equal(currentWaveform.SubmitInterval * 2, second.Elapsed);
        AssertWindowSamples(start, second.Samples, windowIndex: 1);
        Assert.Equal(2, sinkMock.BatchCount);
        await scheduler.SetSignalsAsync(sinkMock, [], default);
    }

    // Повторный ID отклоняет замену и оставляет прежние назначения активными.
    [Fact]
    public async Task DuplicateSignalIdRejectsEntireReplacementAndPreservesPublications()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var firstWaveform = CreateWaveformFromDefinition(signal);
        var secondWaveform = CreateWaveformFromDefinition(CreateSecondSignal(signal.SubmitInterval * 2));
        var catalogStub = new SignalCatalogSchedulerStub(firstWaveform, secondWaveform);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        var sinkMock = new SampleBatchSinkMock(timeFake);

        await scheduler.SetSignalsAsync(sinkMock, [firstWaveform.SignalId, secondWaveform.SignalId], default);
        timeFake.SetUtcNow(start.AddMilliseconds(50));
        Assert.Equal((firstWaveform.SignalId, SamplesPerWindow, firstWaveform.SubmitInterval),
            await sinkMock.ReadSubmitAsync());

        timeFake.SetUtcNow(start.AddMilliseconds(75));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => scheduler.SetSignalsAsync(sinkMock,
            [secondWaveform.SignalId, firstWaveform.SignalId, secondWaveform.SignalId], default));

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        var secondWindowBatches = new[]
        {
            await sinkMock.ReadSubmitWithSamplesAsync(),
            await sinkMock.ReadSubmitWithSamplesAsync()
        };
        var firstSignalBatch = Assert.Single(secondWindowBatches,
            batch => batch.SignalId == firstWaveform.SignalId);
        var secondSignalBatch = Assert.Single(secondWindowBatches,
            batch => batch.SignalId == secondWaveform.SignalId);
        Assert.Equal(firstWaveform.SubmitInterval * 2, firstSignalBatch.Elapsed);
        AssertWindowSamples(start, firstSignalBatch.Samples, windowIndex: 1);
        Assert.Equal(secondWaveform.SubmitInterval, secondSignalBatch.Elapsed);
        AssertWindowSamples(start, secondSignalBatch.Samples, windowIndex: 0,
            samplesPerWindow: SamplesPerWindow * 2);
        Assert.Equal(3, sinkMock.BatchCount);
        await scheduler.SetSignalsAsync(sinkMock, [], default);
    }

    [Fact]
    public async Task DuplicateSinkForOneSignalRejectsEntireBatchAndPreservesPublications()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval * 2);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        var firstSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);
        var newSinkMock = new SampleBatchSinkMock(timeFake);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, [firstSinkMock]),
            new SignalPublication(secondSignal, [secondSinkMock])
        ], default);
        timeFake.SetUtcNow(start.AddMilliseconds(50));
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await firstSinkMock.ReadSubmitAsync());

        timeFake.SetUtcNow(start.AddMilliseconds(75));
        await Assert.ThrowsAnyAsync<Exception>(() => scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [newSinkMock, secondSinkMock, newSinkMock])
        ], default));

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        await AssertBothSignalsPublishedOnScheduleAsync(start, secondSignal, firstSinkMock, secondSinkMock);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [])
        ], default);
        Assert.Equal(2, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
        Assert.Equal(0, newSinkMock.BatchCount);
    }

    private async Task AssertBothSignalsPublishedOnScheduleAsync(DateTimeOffset start, SignalDefinition secondSignal,
        SampleBatchSinkMock firstSinkMock, SampleBatchSinkMock secondSinkMock)
    {
        await AssertSecondWindowPublishedAsync(start, [firstSinkMock]);
        var secondSignalBatch = await secondSinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(secondSignal.Id, secondSignalBatch.SignalId);
        Assert.Equal(secondSignal.SubmitInterval, secondSignalBatch.Elapsed);
        AssertWindowSamples(start, secondSignalBatch.Samples, windowIndex: 0, samplesPerWindow: SamplesPerWindow * 2);
    }
}
