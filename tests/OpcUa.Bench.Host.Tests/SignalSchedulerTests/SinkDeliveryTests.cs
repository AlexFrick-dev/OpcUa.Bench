using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// Для каждого отсчёта сигнала планировщик вычисляет одно значение и передаёт его всем получателям.
/// При изменении состава получателей источник остаётся прежним. После удаления расписания
/// повторное подключение сигнала создаёт один новый источник для всех получателей.
/// Подключённый в середине окна получатель получает полную пачку в срок, а отключённый
/// перестаёт получать пачки после завершения ApplyAsync. Расписание остальных сохраняется.
/// Отключение последнего получателя дожидается текущего Submit, отбрасывает незавершённое
/// окно и останавливает вычисление отсчётов. Для двух сигналов у одного получателя
/// планировщик вызывает Submit отдельно по каждому сигналу.
/// После отключения от всех сигналов планировщик не удерживает получателя в памяти.
/// </summary>
public sealed class SinkDeliveryTests : SchedulerTestBase, IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");

    public void Dispose() => directory.Delete(recursive: true);

    private async Task<SignalCatalog> CreateCatalogAsync(params SignalDefinition[] definitions)
    {
        var store = new SqliteConfigurationStore(Path.Combine(directory.FullName, Guid.NewGuid() + ".db"));
        store.Initialize();
        await store.SaveSignalsAsync(definitions, default);
        return new SignalCatalog(store);
    }

    [Fact]
    public async Task SignalBatchIsComputedOnceAndDeliveredToBothSinks()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var factorySpy = new SampleSourceFactorySpy();
        var catalog = await CreateCatalogAsync(signal);
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time), catalog);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(firstSinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [signal.Id], default);
        time.Advance(signal.SubmitInterval);

        var first = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var second = await secondSinkMock.ReadSubmitWithSamplesAsync();
        await scheduler.SetSignalsAsync(firstSinkMock, [], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);

        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(1, secondSinkMock.BatchCount);
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.Id, second.SignalId);
        Assert.Equal(new long[] { 0, 1, 2, 3, 4 }, factorySpy.GetValueCallsFor(signal.Id).Order());
        AssertWindowSamples(start, first.Samples, windowIndex: 0);
        Assert.Equal(first.Samples, second.Samples);
    }

    [Fact]
    public async Task SinkChangesReuseSourceUntilSignalIsRemovedAndReadded()
    {
        var timeFake = new FakeTimeProvider();
        var factorySpy = new SampleSourceFactorySpy();
        var catalog = await CreateCatalogAsync(signal);
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(timeFake), catalog);
        var firstSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);
        await scheduler.SetSignalsAsync(firstSinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [signal.Id], default);
        var originalSourceSpy = Assert.IsType<SampleSourceSpy>(Assert.Single(factorySpy.CreateCalls).SourceSpy);

        timeFake.Advance(signal.SubmitInterval);
        await firstSinkMock.ReadBatchAsync();
        await secondSinkMock.ReadBatchAsync();
        Assert.Equal(new long[] { 0, 1, 2, 3, 4 }, originalSourceSpy.GetValueCalls);

        await scheduler.SetSignalsAsync(firstSinkMock, [], default);
        timeFake.Advance(signal.SubmitInterval);
        await secondSinkMock.ReadBatchAsync();
        Assert.Single(factorySpy.CreateCalls);
        Assert.Equal(new long[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, originalSourceSpy.GetValueCalls);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);

        await scheduler.SetSignalsAsync(firstSinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [signal.Id], default);
        Assert.Equal(2, factorySpy.CreateCalls.Count);
        var newSourceSpy = Assert.IsType<SampleSourceSpy>(factorySpy.CreateCalls[1].SourceSpy);
        Assert.NotSame(originalSourceSpy, newSourceSpy);

        timeFake.Advance(signal.SubmitInterval);
        await firstSinkMock.ReadBatchAsync();
        await secondSinkMock.ReadBatchAsync();
        Assert.Equal(2, firstSinkMock.BatchCount);
        Assert.Equal(3, secondSinkMock.BatchCount);
        Assert.Equal(new long[] { 10, 11, 12, 13, 14 }, newSourceSpy.GetValueCalls);
        Assert.Equal(10, originalSourceSpy.GetValueCalls.Count);
        Assert.Equal(2, factorySpy.CreateCalls.Count);
    }

    [Fact]
    public async Task SinkAddedMidWindowReceivesFullBatchAtNextScheduledTime()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var halfWindow = signal.SubmitInterval / 2;
        var catalog = await CreateCatalogAsync(signal);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time), catalog);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var secondSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(firstSinkMock, [signal.Id], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await firstSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(secondSinkMock, [signal.Id], default);
        Assert.Equal(1, firstSinkMock.BatchCount);
        Assert.Equal(0, secondSinkMock.BatchCount);

        time.Advance(halfWindow);
        var first = await firstSinkMock.ReadSubmitWithSamplesAsync();
        var second = await secondSinkMock.ReadSubmitWithSamplesAsync();
        await scheduler.SetSignalsAsync(firstSinkMock, [], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [], default);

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
        var catalog = await CreateCatalogAsync(signal);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time), catalog);
        var firstSinkMock = new SampleBatchSinkMock(time);
        var middleSinkMock = new SampleBatchSinkMock(time);
        var thirdSinkMock = new SampleBatchSinkMock(time);
        var allSinkMocks = new[] { firstSinkMock, middleSinkMock, thirdSinkMock };
        var remainingSinkMocks = new[] { firstSinkMock, thirdSinkMock };

        foreach (var sinkMock in allSinkMocks)
            await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        time.Advance(signal.SubmitInterval);
        foreach (var sinkMock in allSinkMocks)
            Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(middleSinkMock, [], default);
        Assert.All(allSinkMocks, sinkMock => Assert.Equal(1, sinkMock.BatchCount));

        time.Advance(halfWindow);
        await AssertSecondWindowPublishedAsync(start, remainingSinkMocks);

        foreach (var sinkMock in remainingSinkMocks)
            await scheduler.SetSignalsAsync(sinkMock, [], default);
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
        var catalog = await CreateCatalogAsync(signal, controlSignal);
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(time), catalog);
        var sinkMock = new SampleBatchSinkMock(time);
        var controlSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(controlSinkMock, [controlSignal.Id], default);
        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(sinkMock, [], default);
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
        var catalog = await CreateCatalogAsync(signal);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time), catalog);
        var sinkMock = new SampleBatchSinkMock(time, allowSubmitToReturn);

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);

        Task removal;
        try
        {
            time.Advance(signal.SubmitInterval);
            Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval), await sinkMock.ReadSubmitAsync());

            removal = scheduler.SetSignalsAsync(sinkMock, [], default);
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
        var catalog = await CreateCatalogAsync(signal);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time), catalog);
        var remainingSinkMock = new SampleBatchSinkMock(time);
        var removedSinkMock = new SampleBatchSinkMock(time);

        await scheduler.SetSignalsAsync(remainingSinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(removedSinkMock, [signal.Id], default);
        time.Advance(signal.SubmitInterval);
        var firstBatch = (signal.Id, SamplesPerWindow, signal.SubmitInterval);
        Assert.Equal(firstBatch, await remainingSinkMock.ReadSubmitAsync());
        Assert.Equal(firstBatch, await removedSinkMock.ReadSubmitAsync());

        time.Advance(halfWindow);
        await scheduler.SetSignalsAsync(removedSinkMock, [], default);

        time.Advance(halfWindow);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval * 2),
            await remainingSinkMock.ReadSubmitAsync());

        time.Advance(signal.SubmitInterval);
        Assert.Equal((signal.Id, SamplesPerWindow, signal.SubmitInterval * 3),
            await remainingSinkMock.ReadSubmitAsync());

        await scheduler.SetSignalsAsync(remainingSinkMock, [], default);
        Assert.Equal(3, remainingSinkMock.BatchCount);
        Assert.Equal(1, removedSinkMock.BatchCount);
    }

    [Fact]
    public async Task SinkRemovedFromAllSignalsCanBeCollectedWhileSchedulerIsRunning()
    {
        var timeFake = new FakeTimeProvider();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval);
        var catalog = await CreateCatalogAsync(signal, secondSignal);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake), catalog);

        // Тесту после подписки нужна только слабая ссылка на получателя.
        async Task<WeakReference<SampleBatchSinkMock>> SubscribeAsync()
        {
            var sinkMock = new SampleBatchSinkMock(timeFake);
            await scheduler.SetSignalsAsync(sinkMock, [signal.Id, secondSignal.Id], default);
            timeFake.Advance(signal.SubmitInterval);
            var first = await sinkMock.ReadBatchAsync();
            var second = await sinkMock.ReadBatchAsync();
            Assert.Equivalent(new[] { signal.Id, secondSignal.Id }, new[] { first.SignalId, second.SignalId });
            return new WeakReference<SampleBatchSinkMock>(sinkMock);
        }

        var sinkReference = await SubscribeAsync();
        await DisconnectAsync();

        async Task DisconnectAsync()
        {
            if (sinkReference.TryGetTarget(out var sink))
                await scheduler.SetSignalsAsync(sink, [], default);
        }

        // Дадим завершиться продолжениям, из которых тест мог возобновиться синхронно.
        await Task.Yield();
        GC.Collect();
        Assert.False(sinkReference.TryGetTarget(out _));
        GC.KeepAlive(scheduler);
    }

    [Fact]
    public async Task SameSinkReceivesSeparateBatchesForTwoSignalsAppliedTogether()
    {
        var time = new FakeTimeProvider();
        var start = time.GetUtcNow();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval, new SawSourceDefinition(Amplitude: 5, Offset: 15));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(time));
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
}
