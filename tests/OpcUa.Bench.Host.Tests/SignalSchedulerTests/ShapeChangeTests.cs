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
/// Если пакет ждал в очереди, для всех его сигналов действует единое время входа в ApplyAsync.
/// Просроченная пачка учитывает все накопившиеся изменения по времени входа каждого пакета.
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

    /// <summary>Смена формы внутри окна сохраняет сроки последующих публикаций.</summary>
    [Fact]
    public async Task ShapeChangeMidWindowPreservesPhaseAndPublishesOneBatchOnSchedule()
    {
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        SetTime(50);
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.SubmitInterval, first.Elapsed);
        AssertWindowSamples(start, first.Samples, windowIndex: 0);

        SetTime(75);
        catalogStub.RaiseWaveformsChanged(new WaveformChangeSetStub(WithOffset(ToWaveform(signal), 15)));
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

    /// <summary>Отсчёт на времени получения изменения уже использует новую форму.</summary>
    [Fact]
    public async Task SampleAtApplyTimeUsesNewShape()
    {
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        SetTime(50);
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.SubmitInterval, first.Elapsed);
        AssertWindowSamples(start, first.Samples, windowIndex: 0);

        SetTime(70);
        catalogStub.RaiseWaveformsChanged(new WaveformChangeSetStub(WithOffset(ToWaveform(signal), 15)));

        SetTime(100);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 100, [5, 6, 17, 18, 19]);
    }

    /// <summary>Пачка сохраняет промежуточную форму при нескольких изменениях за окно.</summary>
    [Fact]
    public async Task MultipleShapeChangesInOneWindowPreserveIntermediateValues()
    {
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        SetTime(50);
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.SubmitInterval, first.Elapsed);
        AssertWindowSamples(start, first.Samples, windowIndex: 0);

        SetTime(65);
        catalogStub.RaiseWaveformsChanged(new WaveformChangeSetStub(WithOffset(ToWaveform(signal), 15)));
        SetTime(85);
        catalogStub.RaiseWaveformsChanged(new WaveformChangeSetStub(WithOffset(ToWaveform(signal), 25)));

        SetTime(100);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 100, [5, 6, 17, 18, 29]);
    }

    /// <summary>Один ожидающий снимок применяет форму обоих сигналов с общей границы.</summary>
    [Fact]
    public async Task QueuedChangeSetUsesReceiveTimeForBothSignals()
    {
        using var allowSubmit = new ManualResetEventSlim();
        var secondSignal = CreateSecondSignal(signal.SubmitInterval);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);
        var blockingSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(60));
        var catalogStub = new SignalCatalogStub(
            ToWaveform(signal), ToWaveform(secondSignal), ToWaveform(blockingSignal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);
        await scheduler.SetSignalsAsync(secondSinkMock, [secondSignal.Id], default);
        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        SetTime(50);
        Assert.Equal((secondSignal.Id, SamplesPerWindow, signal.SubmitInterval),
            await secondSinkMock.ReadSubmitAsync());
        var first = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, first.SignalId);
        Assert.Equal(signal.SubmitInterval, first.Elapsed);
        AssertWindowSamples(start, first.Samples, windowIndex: 0);

        var blockingSinkMock = new SampleBatchSinkMock(timeFake, allowSubmit);
        try
        {
            await scheduler.SetSignalsAsync(blockingSinkMock, [blockingSignal.Id], default);
            SetTime(60);
            Assert.Equal(blockingSignal.Id, (await blockingSinkMock.ReadSubmitAsync()).SignalId);

            SetTime(75);
            catalogStub.RaiseWaveformsChanged(new WaveformChangeSetStub(
                WithOffset(ToWaveform(signal), 15),
                WithOffset(ToWaveform(secondSignal), 25)));
            SetTime(85);
        }
        finally
        {
            allowSubmit.Set();
        }

        SetTime(100);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 100, [5, 6, 7, 18, 19]);
        await AssertSecondBatchAsync(secondSinkMock, secondSignal.Id, 100, [5, 6, 7, 28, 29]);
    }

    [Fact]
    public async Task OverdueBatchIncludesAllQueuedChangesAtTheirApplyTimes()
    {
        using var allowSubmit = new ManualResetEventSlim();
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        Task firstChange;
        Task secondChange;
        try
        {
            await BlockSchedulerAt60MsAsync(scheduler, allowSubmit);

            SetTime(65);
            firstChange = scheduler.ApplyAsync([new SignalPublication(WithOffset(signal, 15), [sinkMock])], default);
            SetTime(85);
            secondChange = scheduler.ApplyAsync([new SignalPublication(WithOffset(signal, 25), [sinkMock])], default);

            SetTime(110);
            Assert.False(firstChange.IsCompleted);
            Assert.False(secondChange.IsCompleted);
            Assert.Equal(1, sinkMock.BatchCount);
        }
        finally
        {
            allowSubmit.Set();
        }

        await Task.WhenAll(firstChange, secondChange).WaitAsync(TestTimeout);
        await AssertSecondBatchAsync(sinkMock, signal.Id, 110, [5, 6, 17, 18, 29]);
    }

    private async Task BlockSchedulerAt60MsAsync(ISignalScheduler scheduler, ManualResetEventSlim allowSubmit)
    {
        var blockingSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(60));
        var blockingSinkMock = new SampleBatchSinkMock(timeFake, allowSubmit);
        await scheduler.ApplyAsync([new SignalPublication(blockingSignal, [blockingSinkMock])], default);

        // Дожидаемся входа в Submit контрольного сигнала. Выйти из него разрешит сам тест.
        SetTime(60);
        Assert.Equal(blockingSignal.Id, (await blockingSinkMock.ReadSubmitAsync()).SignalId);
    }

    private void SetTime(int elapsedMs) => timeFake.SetUtcNow(start.AddMilliseconds(elapsedMs));

    private static SignalDefinition WithOffset(SignalDefinition original, double offset) =>
        new(original.Id, original.Name, original.Grid, original.SubmitInterval,
            new SawSourceDefinition(Amplitude: 5, Offset: offset));

    private static SignalWaveform ToWaveform(SignalDefinition definition) =>
        new(definition.Id, definition.Grid, definition.Source, definition.SubmitInterval);

    private static SignalWaveform WithOffset(SignalWaveform original, double offset) =>
        original with { Source = new SawSourceDefinition(Amplitude: 5, Offset: offset) };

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

    private sealed class SignalCatalogStub(params SignalWaveform[] waveforms) : ISignalCatalog
    {
        public event Action<IWaveformChangeSet>? WaveformsChanged;

        public Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
            IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalWaveform>>(
                waveforms.Where(waveform => signalIds.Contains(waveform.SignalId)).ToArray());

        public void RaiseWaveformsChanged(IWaveformChangeSet changeSet) => WaveformsChanged?.Invoke(changeSet);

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

    private sealed class WaveformChangeSetStub(params SignalWaveform[] waveforms) : IWaveformChangeSet
    {
        public IReadOnlyList<Guid> SignalIds { get; } = waveforms.Select(waveform => waveform.SignalId).ToArray();

        public IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds) =>
            waveforms.Where(waveform => signalIds.Contains(waveform.SignalId)).ToArray();
    }
}
