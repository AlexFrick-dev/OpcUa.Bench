using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Scheduling.SignalSchedulerTests;

/// <summary>
/// Проверяет реакцию планировщика на событие WaveformsChanged каталога.
///
/// Обработчик возвращает управление каталогу без ожидания создания источников.
/// При событии планировщик выбирает активные сигналы, запрашивает их формы одним пакетом и применяет изменения к публикации.
/// Если в событии нет активных сигналов, планировщик пропускает его.
/// Изменение, пришедшее во время начального чтения формы, планировщик применяет после подключения, не теряя событие.
/// Повторное применение допускается, если начальное чтение уже вернуло новую форму.
/// При освобождении планировщик снимает подписку на событие каталога.
/// После обработки события планировщик освобождает снимок изменений.
/// </summary>
public sealed class WaveformsChangedTests : SchedulerTestBase
{
    /// <summary>Планировщик запрашивает из снимка изменения только активные сигналы одним вызовом.</summary>
    [Fact]
    public async Task WaveformsChangedRequestsActiveSignalsTogetherAndAppliesThemToNextPublication()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var inactive = signal;
        var firstActive = CreateSecondSignal(signal.SubmitInterval);
        var secondActive = CreateSecondSignal(signal.SubmitInterval);
        var catalogStub = new SignalCatalogStub(
            ToWaveform(inactive), ToWaveform(firstActive), ToWaveform(secondActive));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [firstActive.Id, secondActive.Id], default);
        timeFake.Advance(signal.SubmitInterval);
        var firstBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        var secondBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(new[] { firstActive.Id, secondActive.Id }.Order().ToArray(),
            new[] { firstBatch.SignalId, secondBatch.SignalId }.Order().ToArray());

        var changeSet = new WaveformChangeSetSpy(
            WithOffset(ToWaveform(inactive), 35),
            WithOffset(ToWaveform(firstActive), 15),
            WithOffset(ToWaveform(secondActive), 25));
        timeFake.Advance(TimeSpan.FromMilliseconds(10));
        catalogStub.RaiseWaveformsChanged(changeSet);

        var requestedIds = await changeSet.FirstGetWaveformsCall.WaitAsync(TestTimeout);
        Assert.Equal(new[] { firstActive.Id, secondActive.Id }, requestedIds);

        timeFake.Advance(TimeSpan.FromMilliseconds(40));
        var changedBatches = new[]
        {
            await sinkMock.ReadSubmitWithSamplesAsync(),
            await sinkMock.ReadSubmitWithSamplesAsync()
        }.ToDictionary(batch => batch.SignalId);

        Assert.Equal(TimeSpan.FromMilliseconds(100), changedBatches[firstActive.Id].Elapsed);
        Assert.Equal(TimeSpan.FromMilliseconds(100), changedBatches[secondActive.Id].Elapsed);
        AssertSamples(changedBatches[firstActive.Id].Samples, start, [5, 16, 17, 18, 19]);
        AssertSamples(changedBatches[secondActive.Id].Samples, start, [5, 26, 27, 28, 29]);
        Assert.Equal(1, changeSet.GetWaveformsCallCount);
    }

    /// <summary>Событие только с неактивным сигналом не запрашивает формы и не меняет активную публикацию.</summary>
    [Fact]
    public async Task WaveformsChangedWithoutActiveSignalsIsIgnored()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var inactive = CreateSecondSignal(signal.SubmitInterval);
        var catalogStub = new SignalCatalogStub(ToWaveform(signal), ToWaveform(inactive));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        timeFake.Advance(signal.SubmitInterval);
        var firstBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, firstBatch.SignalId);

        var changeSet = new WaveformChangeSetSpy(WithOffset(ToWaveform(inactive), 35));
        timeFake.Advance(TimeSpan.FromMilliseconds(10));
        catalogStub.RaiseWaveformsChanged(changeSet);

        timeFake.Advance(TimeSpan.FromMilliseconds(40));
        var nextBatch = await sinkMock.ReadSubmitWithSamplesAsync();

        Assert.Equal(signal.Id, nextBatch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(100), nextBatch.Elapsed);
        AssertSamples(nextBatch.Samples, start, [5, 6, 7, 8, 9]);
        Assert.Equal(0, changeSet.GetWaveformsCallCount);
    }

    /// <summary>Изменение, пришедшее во время начального чтения формы, применяется после подключения.</summary>
    [Fact]
    public async Task WaveformChangeDuringInitialReadIsAppliedAfterConnection()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var catalogStub = new SignalCatalogStub(ToWaveform(signal)) { BlockWaveformsRead = true };
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        var changeSet = new WaveformChangeSetSpy(WithOffset(ToWaveform(signal), 15));

        var connection = scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        try
        {
            var requestedIds = await catalogStub.FirstGetWaveformsCall.WaitAsync(TestTimeout);
            Assert.Equal(new[] { signal.Id }, requestedIds);

            timeFake.Advance(TimeSpan.FromMilliseconds(20));
            catalogStub.RaiseWaveformsChanged(changeSet);
        }
        finally
        {
            catalogStub.ReleaseWaveformsRead();
        }

        await connection.WaitAsync(TestTimeout);
        var changedIds = await changeSet.FirstGetWaveformsCall.WaitAsync(TestTimeout);
        Assert.Equal(new[] { signal.Id }, changedIds);

        timeFake.Advance(TimeSpan.FromMilliseconds(30));
        var batch = await sinkMock.ReadSubmitWithSamplesAsync();

        Assert.Equal(signal.Id, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(50), batch.Elapsed);
        Assert.Equal(
            Enumerable.Range(0, SamplesPerWindow).Select(index => start.AddMilliseconds(index * 10)),
            batch.Samples.Select(sample => sample.SourceTimestamp));
        Assert.Equal(new[] { 0d, 1d, 12d, 13d, 14d },
            batch.Samples.Select(sample => sample.Value.AsDouble()));
        Assert.Equal(1, changeSet.GetWaveformsCallCount);
    }

    /// <summary>При освобождении планировщик снимает подписку на изменение форм каталога.</summary>
    [Fact]
    public async Task DisposeAsyncUnsubscribesFromWaveformsChanged()
    {
        var timeFake = new FakeTimeProvider();
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake), catalogStub);

        try
        {
            await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
            Assert.Equal(1, catalogStub.WaveformsChangedSubscriberCount);
        }
        finally
        {
            await scheduler.DisposeAsync();
        }

        Assert.Equal(0, catalogStub.WaveformsChangedSubscriberCount);
    }

    /// <summary>После передачи новой формы планировщик больше не удерживает снимок события.</summary>
    [Fact]
    public async Task ProcessedWaveformChangeSetCanBeCollected()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        timeFake.Advance(signal.SubmitInterval);
        var firstBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, firstBatch.SignalId);

        timeFake.Advance(TimeSpan.FromMilliseconds(10));
        var changeSetReference = RaiseWaveformsChanged(catalogStub, WithOffset(ToWaveform(signal), 15));
        timeFake.Advance(TimeSpan.FromMilliseconds(40));

        var changedBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, changedBatch.SignalId);
        AssertSamples(changedBatch.Samples, start, [5, 16, 17, 18, 19]);

        CollectGarbage();
        Assert.False(changeSetReference.TryGetTarget(out _));
    }

    /// <summary>Пакеты, полученные во время Submit, сохраняют время получения и применяются по порядку.</summary>
    [Fact]
    public async Task QueuedWaveformChangesUseReceiveTimeAndPreserveOrder()
    {
        using var allowSubmitToReturn = new ManualResetEventSlim();
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var blockingSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(60));
        var catalogStub = new SignalCatalogStub(ToWaveform(signal), ToWaveform(blockingSignal));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var blockingSinkMock = new SampleBatchSinkMock(timeFake, allowSubmitToReturn);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        var firstChangeSet = new WaveformChangeSetSpy(WithOffset(ToWaveform(signal), 15));
        var secondChangeSet = new WaveformChangeSetSpy(WithOffset(ToWaveform(signal), 25));

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(blockingSinkMock, [blockingSignal.Id], default);

        timeFake.SetUtcNow(start.AddMilliseconds(50));
        var firstBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, firstBatch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(50), firstBatch.Elapsed);

        try
        {
            timeFake.SetUtcNow(start.AddMilliseconds(60));
            var blockingBatch = await blockingSinkMock.ReadSubmitWithSamplesAsync();
            Assert.Equal(blockingSignal.Id, blockingBatch.SignalId);

            timeFake.SetUtcNow(start.AddMilliseconds(65));
            catalogStub.RaiseWaveformsChanged(firstChangeSet);

            timeFake.SetUtcNow(start.AddMilliseconds(85));
            catalogStub.RaiseWaveformsChanged(secondChangeSet);

            timeFake.SetUtcNow(start.AddMilliseconds(110));
        }
        finally
        {
            allowSubmitToReturn.Set();
        }

        await Task.WhenAll(firstChangeSet.FirstGetWaveformsCall, secondChangeSet.FirstGetWaveformsCall)
            .WaitAsync(TestTimeout);
        Assert.Equal(new[] { signal.Id }, await firstChangeSet.FirstGetWaveformsCall);
        Assert.Equal(new[] { signal.Id }, await secondChangeSet.FirstGetWaveformsCall);

        var changedBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, changedBatch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(110), changedBatch.Elapsed);
        AssertSamples(changedBatch.Samples, start, [5, 6, 17, 18, 29]);
    }

    /// <summary>Событие, поставленное в очередь до снятия связи, запрашивает форму активного сигнала.</summary>
    [Fact]
    public async Task QueuedWaveformChangeBeforeSignalRemovalRequestsItsWaveform()
    {
        using var allowSubmitToReturn = new ManualResetEventSlim();
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var blockingSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(60));
        var catalogStub = new SignalCatalogStub(ToWaveform(signal), ToWaveform(blockingSignal));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var blockingSinkMock = new SampleBatchSinkMock(timeFake, allowSubmitToReturn);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        var changeSet = new WaveformChangeSetSpy(WithOffset(ToWaveform(signal), 15));

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        await scheduler.SetSignalsAsync(blockingSinkMock, [blockingSignal.Id], default);

        timeFake.SetUtcNow(start.AddMilliseconds(50));
        var firstBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, firstBatch.SignalId);

        Task removeSignal;
        try
        {
            timeFake.SetUtcNow(start.AddMilliseconds(60));
            var blockingBatch = await blockingSinkMock.ReadSubmitWithSamplesAsync();
            Assert.Equal(blockingSignal.Id, blockingBatch.SignalId);

            timeFake.SetUtcNow(start.AddMilliseconds(65));
            catalogStub.RaiseWaveformsChanged(changeSet);

            timeFake.SetUtcNow(start.AddMilliseconds(85));
            removeSignal = scheduler.SetSignalsAsync(sinkMock, [], default);
            Assert.False(removeSignal.IsCompleted);

            timeFake.SetUtcNow(start.AddMilliseconds(110));
        }
        finally
        {
            allowSubmitToReturn.Set();
        }

        await removeSignal.WaitAsync(TestTimeout);
        var requestedIds = await changeSet.FirstGetWaveformsCall.WaitAsync(TestTimeout);

        Assert.Equal(new[] { signal.Id }, requestedIds);
        Assert.Equal(1, changeSet.GetWaveformsCallCount);
        Assert.Equal(1, sinkMock.BatchCount);
    }

    /// <summary>Каталог завершает вызов события, пока фабрика ещё создаёт источник для новой формы.</summary>
    [Fact]
    public async Task WaveformsChangedReturnsWithoutWaitingForSourceCreation()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var updated = WithOffset(ToWaveform(signal), 15);
        var createStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowCreateToReturn = new ManualResetEventSlim();
        var factorySpy = new SampleSourceFactorySpy(onCreateWaveform: waveform =>
        {
            if (waveform != updated)
                return;

            createStarted.TrySetResult();
            allowCreateToReturn.Wait();
        });
        await using var scheduler = new SignalScheduler(factorySpy, new PublicationClock(timeFake), catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        timeFake.Advance(signal.SubmitInterval);
        var firstBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        AssertWindowSamples(start, firstBatch.Samples, windowIndex: 0);

        timeFake.Advance(TimeSpan.FromMilliseconds(10));
        var changeSetSpy = new WaveformChangeSetSpy(updated);
        var raise = Task.Run(() => catalogStub.RaiseWaveformsChanged(changeSetSpy));
        try
        {
            await createStarted.Task.WaitAsync(TestTimeout);
            await Task.WhenAny(raise, Task.Delay(TestTimeout));
            Assert.True(raise.IsCompleted, "Обработчик WaveformsChanged ожидает завершения Create.");
        }
        finally
        {
            allowCreateToReturn.Set();
            await raise.WaitAsync(TestTimeout);
        }

        timeFake.Advance(TimeSpan.FromMilliseconds(40));
        var changedBatch = await sinkMock.ReadSubmitWithSamplesAsync();
        AssertSamples(changedBatch.Samples, start, [5, 16, 17, 18, 19]);
    }

    /// <summary>Ошибка подготовки одной формы не применяет частично остальные изменения пакета.</summary>
    [Fact]
    public async Task WaveformsChangedPreparationFailurePreservesAllActiveSchedules()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var firstActive = signal;
        var secondActive = CreateSecondSignal(signal.SubmitInterval);
        var sourceFactory = new FailingWaveformSourceFactory(secondActive.Id);
        var catalogStub = new SignalCatalogStub(ToWaveform(firstActive), ToWaveform(secondActive));
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(sourceFactory, new PublicationClock(timeFake), catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [firstActive.Id, secondActive.Id], default);
        timeFake.SetUtcNow(start.AddMilliseconds(50));
        var firstBatches = new[]
        {
            await sinkMock.ReadSubmitWithSamplesAsync(),
            await sinkMock.ReadSubmitWithSamplesAsync()
        }.ToDictionary(batch => batch.SignalId);
        AssertWindowSamples(start, firstBatches[firstActive.Id].Samples, windowIndex: 0);
        AssertWindowSamples(start, firstBatches[secondActive.Id].Samples, windowIndex: 0);

        var changeSet = new WaveformChangeSetSpy(
            WithOffset(ToWaveform(firstActive), 15),
            WithOffset(ToWaveform(secondActive), 25));
        timeFake.SetUtcNow(start.AddMilliseconds(60));
        catalogStub.RaiseWaveformsChanged(changeSet);

        await sourceFactory.FailureAttempted.WaitAsync(TestTimeout);

        timeFake.SetUtcNow(start.AddMilliseconds(100));
        var nextBatches = new[]
        {
            await sinkMock.ReadSubmitWithSamplesAsync(),
            await sinkMock.ReadSubmitWithSamplesAsync()
        }.ToDictionary(batch => batch.SignalId);

        Assert.Equal(TimeSpan.FromMilliseconds(100), nextBatches[firstActive.Id].Elapsed);
        Assert.Equal(TimeSpan.FromMilliseconds(100), nextBatches[secondActive.Id].Elapsed);
        AssertSamples(nextBatches[firstActive.Id].Samples, start, [5, 6, 7, 8, 9]);
        AssertSamples(nextBatches[secondActive.Id].Samples, start, [5, 6, 7, 8, 9]);
        Assert.Equal(1, changeSet.GetWaveformsCallCount);
    }

    private static SignalWaveform ToWaveform(SignalDefinition definition) =>
        new(definition.Id, definition.Grid, definition.Source, definition.SubmitInterval);

    private static SignalWaveform WithOffset(SignalWaveform waveform, double offset) =>
        waveform with { Source = new SawSourceDefinition(Amplitude: 5, Offset: offset) };

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<IWaveformChangeSet> RaiseWaveformsChanged(
        SignalCatalogStub catalogStub, SignalWaveform waveform)
    {
        var changeSet = new WaveformChangeSetSpy(waveform);
        var reference = new WeakReference<IWaveformChangeSet>(changeSet);
        catalogStub.RaiseWaveformsChanged(changeSet);
        return reference;
    }

    private static void CollectGarbage()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    private static void AssertSamples(SignalSample[] samples, DateTimeOffset start, double[] expectedValues)
    {
        Assert.Equal(expectedValues.Length, samples.Length);
        for (int i = 0; i < samples.Length; i++)
        {
            Assert.Equal(start + TimeSpan.FromMilliseconds(50 + i * 10), samples[i].SourceTimestamp);
            Assert.Equal(expectedValues[i], samples[i].Value.AsDouble(), 8);
        }
    }

    private sealed class SignalCatalogStub(params SignalWaveform[] waveforms) : ISignalCatalog
    {
        private readonly TaskCompletionSource<Guid[]> firstGetWaveformsCall =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource allowWaveformsReadToReturn =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Action<IWaveformChangeSet>? waveformsChanged;

        public event Action<IWaveformChangeSet>? WaveformsChanged
        {
            add => waveformsChanged += value;
            remove => waveformsChanged -= value;
        }

        public bool BlockWaveformsRead { get; set; }

        public int WaveformsChangedSubscriberCount => waveformsChanged?.GetInvocationList().Length ?? 0;

        public Task<Guid[]> FirstGetWaveformsCall => firstGetWaveformsCall.Task;

        public void ReleaseWaveformsRead() => allowWaveformsReadToReturn.TrySetResult();

        public async Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
            IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken)
        {
            firstGetWaveformsCall.TrySetResult(signalIds.ToArray());
            if (BlockWaveformsRead)
                await allowWaveformsReadToReturn.Task.WaitAsync(cancellationToken);

            return waveforms.Where(waveform => signalIds.Contains(waveform.SignalId)).ToArray();
        }

        public void RaiseWaveformsChanged(IWaveformChangeSet changeSet) => waveformsChanged?.Invoke(changeSet);

        public Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SignalDefinition>> ResolveAsync(
            SignalSelection selection, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(Guid signalId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class WaveformChangeSetSpy(params SignalWaveform[] waveforms) : IWaveformChangeSet
    {
        private readonly TaskCompletionSource<Guid[]> firstGetWaveformsCall =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<Guid> SignalIds { get; } = waveforms.Select(waveform => waveform.SignalId).ToArray();

        public Task<Guid[]> FirstGetWaveformsCall => firstGetWaveformsCall.Task;

        public int GetWaveformsCallCount { get; private set; }

        public IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds)
        {
            GetWaveformsCallCount++;
            var requestedIds = signalIds.ToArray();
            firstGetWaveformsCall.TrySetResult(requestedIds);
            return waveforms.Where(waveform => requestedIds.Contains(waveform.SignalId)).ToArray();
        }
    }

    private sealed class FailingWaveformSourceFactory(Guid failingSignalId) : ISampleSourceFactory
    {
        private readonly SampleSourceFactory inner = new();
        private readonly TaskCompletionSource failureAttempted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task FailureAttempted => failureAttempted.Task;

        public ISampleSource Create(SignalDefinition definition) => inner.Create(definition);

        public ISampleSource Create(SignalWaveform waveform)
        {
            if (waveform.SignalId == failingSignalId &&
                waveform.Source is SawSourceDefinition { Offset: 25 })
            {
                failureAttempted.TrySetResult();
                throw new InvalidOperationException("Не удалось подготовить форму сигнала.");
            }

            return inner.Create(waveform);
        }
    }
}
