using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// При отмене до вызова, в очереди или во время создания источника ApplyAsync
/// выбрасывает OperationCanceledException и отклоняет весь пакет. Предыдущие изменения
/// остаются в силе. Отмена токена после успешного завершения ApplyAsync сохраняет
/// принятую смену получателя и расписание публикации.
/// </summary>
public sealed class ApplyCancellationTests : SchedulerTestBase
{
    // Проверяет, что отменённое до обработки подключение получателя не меняет принятое назначение.
    [Fact]
    public async Task CancellationBeforeAssignmentPreservesAcceptedSinkChange()
    {
        var time = new FakeTimeProvider();
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time),
            catalogStub);
        var (start, originalSinkMock, currentSinkMock) =
            await ChangeSinkMidWindowWithSetSignalsAsync(scheduler, time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduler.SetSignalsAsync(
            originalSinkMock, [signal.Id], new CancellationToken(canceled: true)));

        time.Advance(signal.SubmitInterval / 2);
        await AssertSecondWindowPublishedAsync(start, [currentSinkMock]);
        await scheduler.SetSignalsAsync(currentSinkMock, [], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
    }

    // Проверяет, что отменённое изменение в очереди не меняет уже принятое назначение.
    [Fact]
    public async Task CancellationWhileQueuedPreservesAcceptedSinkChange()
    {
        var time = new FakeTimeProvider();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval / 2);
        var catalogStub = new SignalCatalogStub(ToWaveform(signal), ToWaveform(secondSignal));
        var createStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowCreateToReturn = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var factorySpy = new SampleSourceFactorySpy(onCreateWaveform: waveform =>
        {
            if (waveform.SignalId != secondSignal.Id)
                return;

            createStarted.SetResult();
            if (!allowCreateToReturn.Wait(TestTimeout))
                throw new TimeoutException("Тест не разрешил завершить Create.");
        });
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time), catalogStub);
        var secondSinkMock = new SampleBatchSinkMock(time);
        var (start, originalSinkMock, currentSinkMock) =
            await ChangeSinkMidWindowWithSetSignalsAsync(scheduler, time);

        var addingSignal = Task.Run(() => scheduler.SetSignalsAsync(secondSinkMock, [secondSignal.Id], default));
        Task queued;
        try
        {
            await createStarted.Task.WaitAsync(TestTimeout);
            queued = scheduler.SetSignalsAsync(originalSinkMock, [signal.Id], cancellation.Token);
            Assert.False(queued.IsCompleted);
            cancellation.Cancel();
        }
        finally
        {
            allowCreateToReturn.Set();
        }

        await addingSignal.WaitAsync(TestTimeout);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(TestTimeout));
        time.Advance(signal.SubmitInterval / 2);
        await AssertSecondWindowPublishedAsync(start, [currentSinkMock]);
        var secondBatch = await secondSinkMock.ReadSubmitAsync();
        Assert.Equal((secondSignal.Id, signal.SubmitInterval * 2), (secondBatch.SignalId, secondBatch.Elapsed));

        await scheduler.SetSignalsAsync(originalSinkMock, [], default);
        await scheduler.SetSignalsAsync(currentSinkMock, [], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
    }

    // Проверяет, что отмена во время создания источника сохраняет прежние назначения.
    [Fact]
    public async Task CancellationDuringSourceCreationRejectsNewAssignment()
    {
        var time = new FakeTimeProvider();
        using var cancellation = new CancellationTokenSource();
        // Если второй сигнал попадёт в расписание, его срок наступит раньше 100 мс.
        var secondSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(20));
        var catalogStub = new SignalCatalogStub(ToWaveform(signal), ToWaveform(secondSignal));
        var factorySpy = new SampleSourceFactorySpy(onCreateWaveform: waveform =>
        {
            if (waveform.SignalId == secondSignal.Id)
                cancellation.Cancel();
        });
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time), catalogStub);
        var secondSinkMock = new SampleBatchSinkMock(time);
        var (start, originalSinkMock, currentSinkMock) =
            await ChangeSinkMidWindowWithSetSignalsAsync(scheduler, time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            scheduler.SetSignalsAsync(secondSinkMock, [secondSignal.Id], cancellation.Token));
        Assert.True(cancellation.IsCancellationRequested);

        time.Advance(signal.SubmitInterval / 2);
        await AssertSecondWindowPublishedAsync(start, [currentSinkMock]);
        await scheduler.SetSignalsAsync(currentSinkMock, [], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);
    }

    [Fact]
    public async Task CancellationAfterApplyCompletesDoesNotRevertSinkChange()
    {
        var time = new FakeTimeProvider();
        using var cancellation = new CancellationTokenSource();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));

        var (start, originalSinkMock, currentSinkMock) =
            await ChangeSinkMidWindowAsync(scheduler, time, cancellation.Token);
        cancellation.Cancel();

        time.Advance(signal.SubmitInterval / 2);
        await AssertSecondWindowPublishedAsync(start, [currentSinkMock]);
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
    }

    private async Task<(DateTimeOffset Start, SampleBatchSinkMock OriginalSinkMock, SampleBatchSinkMock CurrentSinkMock)>
        ChangeSinkMidWindowAsync(ISignalScheduler scheduler, FakeTimeProvider time, CancellationToken changeToken = default)
    {
        var start = time.GetUtcNow();
        var originalSinkMock = new SampleBatchSinkMock(time);
        var currentSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [originalSinkMock])], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await originalSinkMock.ReadSubmitAsync());

        time.Advance(signal.SubmitInterval / 2);
        await scheduler.ApplyAsync([new SignalPublication(signal, [currentSinkMock])], changeToken);
        return (start, originalSinkMock, currentSinkMock);
    }

    private async Task<(DateTimeOffset Start, SampleBatchSinkMock OriginalSinkMock, SampleBatchSinkMock CurrentSinkMock)>
        ChangeSinkMidWindowWithSetSignalsAsync(
            ISignalScheduler scheduler, FakeTimeProvider time, CancellationToken changeToken = default)
    {
        var start = time.GetUtcNow();
        var originalSinkMock = new SampleBatchSinkMock(time);
        var currentSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(originalSinkMock, [signal.Id], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await originalSinkMock.ReadSubmitAsync());

        time.Advance(signal.SubmitInterval / 2);
        await scheduler.SetSignalsAsync(currentSinkMock, [signal.Id], changeToken);
        await scheduler.SetSignalsAsync(originalSinkMock, [], changeToken);
        return (start, originalSinkMock, currentSinkMock);
    }
}
