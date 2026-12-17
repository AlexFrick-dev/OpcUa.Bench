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
/// Для двух получателей одного сигнала планировщик вычисляет каждый отсчёт один раз
/// и передаёт обоим одинаковые значения и метки времени в одном порядке.
/// Если второй получатель подключается в 75 мс, в 100 мс оба получают полную пачку
/// за окно [50, 100) мс со значениями от 5 до 9.
/// Если в 75 мс отключить второго из трёх получателей, в 100 мс первый и третий
/// получают все пять отсчётов за окно [50, 100) мс со значениями от 5 до 9.
/// Если в 75 мс отключить последнего получателя, планировщик отбрасывает отсчёты
/// за 50, 60 и 70 мс без внеочередной публикации. В 100 мс он не вычисляет
/// и не передаёт следующую пачку этого сигнала.
/// Если при отключении последнего получателя ещё выполняется Submit,
/// ApplyAsync завершается успешно только после возврата из Submit.
/// Если в 75 мс отключить одного из двух получателей, после завершения ApplyAsync
/// планировщик вызывает Submit в 100 и 150 мс только для оставшегося получателя.
/// Повторное применение той же конфигурации в 75 мс не вызывает внеочередной публикации.
/// В 100 мс планировщик передаёт отсчёты за 50, 60, 70, 80 и 90 мс со значениями от 5 до 9.
/// Если в 75 мс отключить сигнал B, пропустив в пакете сигнал A, то в 100 мс
/// планировщик передаёт обоим получателям сигнала A полную пачку за окно [50, 100) мс.
/// После пустого пакета в 75 мс оба сигнала сохраняют свои расписания и получателей.
/// В 100 мс планировщик передаёт вторую пачку из пяти отсчётов первого сигнала
/// и первую пачку из десяти отсчётов второго сигнала.
/// Если для сигнала без расписания передать пустой список получателей, планировщик
/// не создаёт для него источник и продолжает публиковать действующий сигнал по расписанию.
/// Если в одном пакете для двух сигналов указан один получатель, планировщик вызывает
/// у него Submit отдельно для каждого сигнала. Например, в 50 мс он передаёт
/// значения от 0 до 4 для первого сигнала и от 10 до 14 для второго.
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
/// При опоздании планировщик объединяет в одну пачку отсчёты только из завершённых окон.
/// Например, при первом пробуждении через 130 мс он передаёт 10 отсчётов первого сигнала за один вызов.
/// </summary>
public sealed class SignalSchedulerTests
{
    private const int SubmitIntervalMs = 50;
    private const int SampleStepMs = 10;
    private const int SamplesPerWindow = SubmitIntervalMs / SampleStepMs;
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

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
    public async Task SignalBatchIsComputedOnceAndDeliveredToBothSinks()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var factorySpy = new SampleSourceFactorySpy();
        await using var scheduler = new SignalScheduler(factorySpy, time);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [firstSinkMock, secondSinkMock])], default);
        time.Advance(signal.SubmitInterval);

        var first = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var second = await secondSinkMock.ReadSubmitWithSamplesAsync();
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);

        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.Id, second.SignalId);
        Assert.Equal(new long[] { 0, 1, 2, 3, 4 }, factorySpy.GetValueCallsFor(signal.Id).Order());
        AssertWindowSamples(start, first.Samples, windowIndex: 0);
        Assert.Equal(first.Samples, second.Samples);
    }

    [Fact]
    public async Task SinkAddedMidWindowReceivesFullBatchAtNextScheduledTime()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [firstSinkMock])], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await firstSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(signal, [firstSinkMock, secondSinkMock])], default);
        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);

        time.Advance(halfWindow);
        var first = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var second = await secondSinkMock.ReadSubmitWithSamplesAsync();
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);

        Assert.Equal(2, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
        var expectedSubmit = (signal.Id, signal.SubmitInterval * 2);
        Assert.Equal(expectedSubmit, (first.SignalId, first.Elapsed));
        Assert.Equal(expectedSubmit, (second.SignalId, second.Elapsed));

        AssertWindowSamples(start, second.Samples, windowIndex: 1);
        Assert.Equal(first.Samples, second.Samples);
    }

    [Fact]
    public async Task RemainingSinksStayOnScheduleWhenOneIsRemovedMidWindow()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var middleSinkMock = new SampleBatchSinkMock(time);
        var thirdSinkMock = new SampleBatchSinkMock(time);
        var allSinkMocks = new[] { firstSinkMock, middleSinkMock, thirdSinkMock };
        var remainingSinkMocks = new[] { firstSinkMock, thirdSinkMock };

        await scheduler.ApplyAsync([new SignalPublication(signal, allSinkMocks)], default);
        time.Advance(signal.SubmitInterval);
        foreach (var sinkMock in allSinkMocks)
            Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(signal, remainingSinkMocks)], default);
        Assert.All(allSinkMocks, sinkMock => Assert.Equal(1, sinkMock.BatchCount));

        time.Advance(halfWindow);
        await AssertSecondWindowPublishedAsync(start, remainingSinkMocks);

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.All(remainingSinkMocks, sinkMock => Assert.Equal(2, sinkMock.BatchCount));
        Assert.Equal(1, middleSinkMock.BatchCount);
    }

    [Fact]
    public async Task RemovingLastSinkMidWindowDiscardsPendingSamplesAndStopsPublication()
    {
        var time = new FakeTimeProvider();
        var halfWindow = signal.SubmitInterval / 2;
        var controlSignal = CreateSecondSignal(signal.SubmitInterval * 2 + halfWindow);
        var factorySpy = new SampleSourceFactorySpy();
        await using var scheduler = new SignalScheduler(factorySpy, time);
        var sinkMock = new SampleBatchSinkMock(time);
        var controlSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, [sinkMock]),
            new SignalPublication(controlSignal, [controlSinkMock])
        ], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(1, sinkMock.BatchCount);

        // К моменту контрольной публикации в 125 мс планировщик уже прошёл отметку 100 мс.
        time.Advance(signal.SubmitInterval);
        var control = await controlSinkMock.ReadSubmitAsync();
        Assert.Equal((controlSignal.Id, controlSignal.SubmitInterval), (control.SignalId, control.Elapsed));
        Assert.Equal(1, sinkMock.BatchCount);
        Assert.Equal(new long[] { 0, 1, 2, 3, 4 }, factorySpy.GetValueCallsFor(signal.Id).Order());
    }

    [Fact]
    public async Task RemovingLastSinkWaitsForInProgressSubmit()
    {
        var time = new FakeTimeProvider();
        using var allowSubmitToReturn = new ManualResetEventSlim();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var sinkMock = new SampleBatchSinkMock(time, allowSubmitToReturn);

        await scheduler.ApplyAsync([new SignalPublication(signal, [sinkMock])], default);

        Task removal;
        try
        {
            time.Advance(signal.SubmitInterval);
            Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

            removal = scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
            Assert.False(removal.IsCompleted);
        }
        finally
        {
            allowSubmitToReturn.Set();
        }

        await removal.WaitAsync(TestTimeout);
    }

    [Fact]
    public async Task RemovedSinkReceivesNoFurtherBatchesAfterApplyAsyncCompletes()
    {
        var time = new FakeTimeProvider();
        var halfWindow = signal.SubmitInterval / 2;
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var remainingSinkMock = new SampleBatchSinkMock(time);
        var removedSinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([new SignalPublication(signal, [remainingSinkMock, removedSinkMock])], default);
        time.Advance(signal.SubmitInterval);
        var firstBatch = (signal.Id, SamplesPerWindow, signal.SubmitInterval);
        Assert.Equal(firstBatch, await remainingSinkMock.ReadSubmitAsync());
        Assert.Equal(firstBatch, await removedSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.ApplyAsync([new SignalPublication(signal, [remainingSinkMock])], default);

        time.Advance(halfWindow);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval * 2),
            await remainingSinkMock.ReadSubmitAsync());

        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval * 3),
            await remainingSinkMock.ReadSubmitAsync());

        await scheduler.ApplyAsync([new SignalPublication(signal, [])], default);
        Assert.Equal(3, remainingSinkMock.BatchCount);
        Assert.Equal(1, removedSinkMock.BatchCount);
    }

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
    public async Task SameSinkReceivesSeparateBatchesForTwoSignalsAppliedTogether()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval, new SawSourceDefinition(Amplitude: 5, Offset: 15));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), time);
        var sinkMock = new SampleBatchSinkMock(time);

        await scheduler.ApplyAsync([
            new SignalPublication(signal, [sinkMock]),
            new SignalPublication(secondSignal, [sinkMock])
        ], default);
        time.Advance(signal.SubmitInterval);

        var submitCalls = new[]
        {
            await sinkMock.ReadSubmitWithSamplesAsync(),
            await sinkMock.ReadSubmitWithSamplesAsync()
        };
        await scheduler.ApplyAsync([
            new SignalPublication(signal, []),
            new SignalPublication(secondSignal, [])
        ], default);

        Assert.Equal(2, sinkMock.BatchCount);
        Assert.All(submitCalls, call => Assert.Equal(signal.SubmitInterval, call.Elapsed));
        var firstSignalBatch = Assert.Single(submitCalls, call => call.SignalId == signal.Id);
        var secondSignalBatch = Assert.Single(submitCalls, call => call.SignalId == secondSignal.Id);
        AssertWindowSamples(start, firstSignalBatch.Samples, windowIndex: 0);
        AssertWindowSamples(start, secondSignalBatch.Samples, windowIndex: 0, valueOffset: 10);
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

    private SignalDefinition CreateSecondSignal(TimeSpan submitInterval, SignalSourceDefinition? source = null) =>
        new(Guid.NewGuid(), SignalName.Parse("Напряжение"), signal.Grid, submitInterval, source ?? signal.Source);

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

    private async Task AssertSecondWindowPublishedAsync(DateTimeOffset start, IEnumerable<SampleBatchSinkMock> sinkMocks)
    {
        foreach (var sinkMock in sinkMocks)
        {
            var batch = await sinkMock.ReadSubmitWithSamplesAsync();
            Assert.Equal(signal.Id, batch.SignalId);
            Assert.Equal(signal.SubmitInterval * 2, batch.Elapsed);
            AssertWindowSamples(start, batch.Samples, windowIndex: 1);
        }
    }

    private static void AssertWindowSamples(DateTimeOffset start, SignalSample[] samples, int windowIndex,
        int samplesPerWindow = SamplesPerWindow, int valueOffset = 0)
    {
        Assert.Equal(samplesPerWindow, samples.Length);
        for (int i = 0; i < samplesPerWindow; i++)
        {
            int sampleIndex = windowIndex * samplesPerWindow + i;
            Assert.Equal(start.AddMilliseconds(sampleIndex * SampleStepMs), samples[i].SourceTimestamp);
            Assert.Equal(sampleIndex + valueOffset, samples[i].Value.AsDouble(), 8);
        }
    }

    private sealed class SampleSourceFactorySpy(Guid? failOnCreateFor = null, Action<SignalDefinition>? onCreate = null)
        : ISampleSourceFactory
    {
        private readonly SampleSourceFactory factory = new();

        public List<(Guid SignalId, SampleSourceSpy? SourceSpy)> CreateCalls { get; } = [];

        public ISampleSource Create(SignalDefinition signal)
        {
            onCreate?.Invoke(signal);
            if (signal.Id == failOnCreateFor)
            {
                CreateCalls.Add((signal.Id, null));
                throw new InvalidOperationException("Ошибка создания источника сигнала.");
            }

            var sourceSpy = new SampleSourceSpy(factory.Create(signal));
            CreateCalls.Add((signal.Id, sourceSpy));
            return sourceSpy;
        }

        public IEnumerable<long> GetValueCallsFor(Guid signalId) =>
            CreateCalls.Where(call => call.SignalId == signalId)
                .SelectMany(call => call.SourceSpy?.GetValueCalls ?? []);
    }

    private sealed class SampleSourceSpy(ISampleSource source) : ISampleSource
    {
        public List<long> GetValueCalls { get; } = [];

        public SignalValue GetValue(long sampleIndex)
        {
            GetValueCalls.Add(sampleIndex);
            return source.GetValue(sampleIndex);
        }
    }

    private sealed class SampleBatchSinkMock(TimeProvider time, ManualResetEventSlim? allowSubmitToReturn = null)
        : ISampleBatchSink
    {
        private readonly long start = time.GetTimestamp();
        private readonly Channel<(Guid SignalId, SignalSample[] Samples, TimeSpan Elapsed)> submitCalls =
            Channel.CreateUnbounded<(Guid, SignalSample[], TimeSpan)>();
        private int batchCount;

        public int BatchCount => Volatile.Read(ref batchCount);

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples)
        {
            Interlocked.Increment(ref batchCount);
            submitCalls.Writer.TryWrite((signalId, samples.ToArray(), time.GetElapsedTime(start)));
            if (allowSubmitToReturn is not null && !allowSubmitToReturn.Wait(TestTimeout))
                throw new TimeoutException("Тест не разрешил завершить Submit.");
        }

        public async Task<(Guid SignalId, int Count)> ReadBatchAsync()
        {
            var (signalId, count, _) = await ReadSubmitAsync();
            return (signalId, count);
        }

        public async Task<(Guid SignalId, int Count, TimeSpan Elapsed)> ReadSubmitAsync()
        {
            var (signalId, samples, elapsed) = await ReadSubmitWithSamplesAsync();
            return (signalId, samples.Length, elapsed);
        }

        public Task<(Guid SignalId, SignalSample[] Samples, TimeSpan Elapsed)> ReadSubmitWithSamplesAsync()
            => submitCalls.Reader.ReadAsync().AsTask().WaitAsync(TestTimeout);
    }
}
