using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// Повторное применение той же конфигурации в 75 мс не вызывает внеочередной публикации.
/// В 100 мс планировщик передаёт отсчёты за 50, 60, 70, 80 и 90 мс со значениями от 5 до 9.
/// Если в 75 мс отключить сигнал B, пропустив в пакете сигнал A, то в 100 мс
/// планировщик передаёт обоим получателям сигнала A полную пачку за окно [50, 100) мс.
/// После пустого пакета в 75 мс оба сигнала сохраняют свои расписания и получателей.
/// В 100 мс планировщик передаёт вторую пачку из пяти отсчётов первого сигнала
/// и первую пачку из десяти отсчётов второго сигнала.
/// Если для сигнала без расписания передать пустой список получателей, планировщик
/// не создаёт для него источник и продолжает публиковать действующий сигнал по расписанию.
/// В 75 мс один пакет меняет получателя сигнала A, отключает сигнал B и добавляет C.
/// Если фабрика не может создать источник C, ApplyAsync выбрасывает исключение
/// и отклоняет весь пакет. В 100 мс планировщик передаёт прежним получателям
/// 5 отсчётов A и 10 отсчётов B. Новому получателю он ничего не передаёт.
/// При отмене до вызова, в очереди или во время создания последнего источника
/// ApplyAsync выбрасывает OperationCanceledException и отклоняет весь пакет.
/// Принятая в 75 мс смена получателя сохраняется. В 100 мс планировщик передаёт
/// полную пачку за окно [50, 100) мс только новому получателю этого сигнала.
/// Отмена в очереди также не мешает предыдущему вызову добавить второй сигнал.
/// Отмена токена сразу после успешного завершения ApplyAsync в 75 мс сохраняет
/// смену получателя. В 100 мс планировщик передаёт только новому получателю
/// отсчёты за 50, 60, 70, 80 и 90 мс со значениями от 5 до 9.
/// </summary>
public sealed class SignalSchedulerTests : global::SignalSchedulerTests.SchedulerTestBase
{
    [Fact]
    public async Task ReapplyingSameConfigurationPreservesSchedule()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);
        time.Advance(signal.SubmitInterval);
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal((signal.Id, signal.SubmitInterval), (first.SignalId, first.Elapsed));
        AssertWindowSamples(start, first.Samples, windowIndex: 0);

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);
        Assert.Equal(1, sinkMock.BatchCount);

        time.Advance(halfWindow);
        var second = await sinkMock.ReadSubmitWithSamplesAsync();
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);

        Assert.Equal(2, sinkMock.BatchCount);
        Assert.Equal((signal.Id, signal.SubmitInterval * 2), (second.SignalId, second.Elapsed));
        AssertWindowSamples(start, second.Samples, windowIndex: 1);
    }

    [Fact]
    public async Task SignalOmittedFromBatchKeepsItsScheduleAndSinks()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var removedSignal = CreateSecondSignal(signal.SubmitInterval);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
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
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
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
        await using var scheduler = new SignalScheduler(factorySpy, time);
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
        await using var scheduler = new SignalScheduler(factorySpy, time);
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
    public async Task CancellationBeforeApplyPreservesAcceptedSinkChange()
    {
        var time = new FakeTimeProvider();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var (start, originalSinkMock, currentSinkMock) = await ChangeSinkMidWindowAsync(scheduler, time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduler.ApplyAsync(
            [new SignalPublication(signal, [originalSinkMock])], new CancellationToken(canceled: true)));

        time.Advance(signal.SubmitInterval / 2);
        await AssertSecondWindowPublishedAsync(start, [currentSinkMock]);
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
    }

    [Fact]
    public async Task CancellationWhileQueuedPreservesAcceptedSinkChange()
    {
        var time = new FakeTimeProvider();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval / 2);
        var createStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowCreateToReturn = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        var factorySpy = new SampleSourceFactorySpy(onCreate: definition =>
        {
            if (definition.Id != secondSignal.Id)
                return;

            createStarted.SetResult();
            if (!allowCreateToReturn.Wait(TestTimeout))
                throw new TimeoutException("Тест не разрешил завершить Create.");
        });
        await using var scheduler = new SignalScheduler(factorySpy, time);
        var secondSinkMock = new SampleBatchSinkMock(time);
        var (start, originalSinkMock, currentSinkMock) = await ChangeSinkMidWindowAsync(scheduler, time);

        var addingSignal = Task.Run(() => scheduler.ApplyAsync(
            [new SignalPublication(secondSignal, [secondSinkMock])], default));
        Task queued;
        try
        {
            await createStarted.Task.WaitAsync(TestTimeout);
            queued = scheduler.ApplyAsync([
                new SignalPublication(signal, [originalSinkMock]),
                new SignalPublication(secondSignal, [])
            ], cancellation.Token);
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

        await scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [])
        ], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
    }

    [Fact]
    public async Task CancellationDuringSourceCreationRejectsEntireBatch()
    {
        var time = new FakeTimeProvider();
        using var cancellation = new CancellationTokenSource();
        // Если второй сигнал попадёт в расписание, его срок наступит раньше 100 мс.
        var secondSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(20));
        var factorySpy = new SampleSourceFactorySpy(onCreate: definition =>
        {
            if (definition.Id == secondSignal.Id)
                cancellation.Cancel();
        });
        await using var scheduler = new SignalScheduler(factorySpy, time);
        var secondSinkMock = new SampleBatchSinkMock(time);
        var (start, originalSinkMock, currentSinkMock) = await ChangeSinkMidWindowAsync(scheduler, time);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scheduler.ApplyAsync([
            new SignalPublication(signal, [originalSinkMock]),
            new SignalPublication(secondSignal, [secondSinkMock])
        ], cancellation.Token));
        Assert.True(cancellation.IsCancellationRequested);

        time.Advance(signal.SubmitInterval / 2);
        await AssertSecondWindowPublishedAsync(start, [currentSinkMock]);
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, originalSinkMock.BatchCount);
        Assert.Equal(1, currentSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);
    }

    [Fact]
    public async Task CancellationAfterApplyCompletesDoesNotRevertSinkChange()
    {
        var time = new FakeTimeProvider();
        using var cancellation = new CancellationTokenSource();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);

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
