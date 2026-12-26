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

    [Fact]
    public async Task SignalOmittedFromBatchKeepsItsScheduleAndSinks()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var removedSignal = CreateSecondSignal(signal.SubmitInterval);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));
        var remainingSinkMocks = new[] { new SampleBatchSinkMock(time), new SampleBatchSinkMock(time) };
        var removedSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, remainingSinkMocks),
            new SignalPublication(removedSignal, [removedSinkMock])
        ], default);
        time.Advance(signal.SubmitInterval);
        foreach (var sinkMock in remainingSinkMocks)
            Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());
        Assert.Equal((removedSignal.Id, SamplesPerWindow, signal.SubmitInterval),
            await removedSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(removedSignal, [])], default);

        time.Advance(halfWindow);
        await AssertSecondWindowPublishedAsync(start, remainingSinkMocks);

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.All(remainingSinkMocks, sinkMock => Assert.Equal(2, sinkMock.BatchCount));
        Assert.Equal(1, removedSinkMock.BatchCount);
    }

    [Fact]
    public async Task EmptyBatchLeavesAllPublicationsUnchanged()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var secondSignal = CreateSecondSignal(signal.SubmitInterval * 2);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, [firstSinkMock]),
            new SignalPublication(secondSignal, [secondSinkMock])
        ], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await firstSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([], default);
        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);

        time.Advance(halfWindow);
        await AssertBothSignalsPublishedOnScheduleAsync(start, secondSignal, firstSinkMock, secondSinkMock);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [])
        ], default);
        Assert.Equal(2, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
    }

    [Fact]
    public async Task RemovingUnscheduledSignalLeavesPublicationsUnchanged()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var unscheduledSignal = CreateSecondSignal(signal.SubmitInterval);
        var factorySpy = new SampleSourceFactorySpy();
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time));
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(unscheduledSignal, [])], default);
        Assert.Equal(1, sinkMock.BatchCount);

        time.Advance(halfWindow);
        await AssertSecondWindowPublishedAsync(start, [sinkMock]);

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(2, sinkMock.BatchCount);
        Assert.DoesNotContain(factorySpy.CreateCalls, call => call.SignalId == unscheduledSignal.Id);
    }

    [Fact]
    public async Task SourceCreationFailureRejectsEntireBatchAndPreservesPublications()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var secondSignal = CreateSecondSignal(signal.SubmitInterval * 2);
        var failingSignal = new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Мощность"),
            signal.Grid, halfWindow, signal.Source);
        var factorySpy = new SampleSourceFactorySpy(failOnCreateFor: failingSignal.Id);
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time));
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);
        var newSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, [firstSinkMock]),
            new SignalPublication(secondSignal, [secondSinkMock])
        ], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await firstSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await Assert.ThrowsAnyAsync<Exception>(() => scheduler.ApplyAsync([
            new SignalPublication(signal, [newSinkMock]),
            new SignalPublication(secondSignal, []),
            new SignalPublication(failingSignal, [newSinkMock])
        ], default));
        Assert.Contains(factorySpy.CreateCalls, call => call.SignalId == failingSignal.Id && call.SourceSpy is null);
        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);
        Assert.Equal(0, newSinkMock.BatchCount);

        time.Advance(halfWindow);
        await AssertBothSignalsPublishedOnScheduleAsync(start, secondSignal, firstSinkMock, secondSinkMock);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [])
        ], default);
        Assert.Equal(2, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
        Assert.Equal(0, newSinkMock.BatchCount);
    }

    [Fact]
    public async Task DuplicateSignalIdRejectsEntireBatchAndPreservesPublications()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval * 2);
        var duplicate = new SignalDefinition(secondSignal.Id, SignalName.Parse("Мощность"),
            secondSignal.Grid, secondSignal.SubmitInterval, secondSignal.Source);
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
            new SignalPublication(secondSignal, [newSinkMock]),
            new SignalPublication(signal, []),
            new SignalPublication(duplicate, [])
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
