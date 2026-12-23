using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// При назначении сигнала по ID планировщик публикует первую пачку по настройкам из каталога.
/// Первое назначение нескольких ID включает отдельную публикацию каждого сигнала.
/// При подключении второго получателя общий сигнал сохраняет расписание и приходит обоим с одинаковыми отсчётами.
/// Отключение второго получателя сохраняет публикации первого и прекращает передачи второму.
/// После отключения последнего получателя незавершённое окно не передаётся.
/// При замене набора общие сигналы сохраняют фазу, а публикации соответствуют новому набору.
/// Неизвестный ID приводит к отклонению замены целиком.
/// Повторяющийся ID приводит к отклонению замены целиком.
/// После отключения последнего получателя новое подключение берёт актуальную форму из каталога.
/// Отключение получателя дожидается завершения начатой передачи.
/// </summary>
public sealed class SetSignalsTests : SchedulerTestBase
{
    [Fact]
    public async Task AssigningSignalByIdPublishesFirstBatchFromCatalogSettings()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var step = TimeSpan.FromMilliseconds(20);
        var interval = TimeSpan.FromMilliseconds(60);
        var waveform = new SignalWaveform(Guid.NewGuid(), new SignalGrid(interval, step),
            new ConstantSourceDefinition(12.5), interval);
        var catalogStub = new SignalCatalogStub(waveform);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        timeFake.Advance(interval);

        var batch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(waveform.SignalId, batch.SignalId);
        Assert.Equal(interval, batch.Elapsed);
        Assert.Collection(batch.Samples,
            sample => AssertSample(sample, start),
            sample => AssertSample(sample, start + step),
            sample => AssertSample(sample, start + step * 2));
    }

    [Fact]
    public async Task AssigningTwoSignalsPublishesBothToFirstSink()
    {
        var timeFake = new FakeTimeProvider();
        var a = CreateWaveform();
        var b = CreateWaveform();
        var catalogStub = new SignalCatalogStub(a, b);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [a.SignalId, b.SignalId], default);
        timeFake.Advance(a.SubmitInterval);

        await ReadPairAsync(sinkMock, a.SignalId, b.SignalId);
        Assert.Equal(2, sinkMock.BatchCount);
    }

    [Fact]
    public async Task SecondSinkJoinsExistingScheduleForSharedSignal()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var a = CreateWaveform();
        var b = CreateWaveform();
        var c = CreateWaveform();
        var catalogStub = new SignalCatalogStub(a, b, c);
        var firstSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(firstSinkMock, [a.SignalId, b.SignalId], default);
        timeFake.Advance(b.SubmitInterval);
        await ReadPairAsync(firstSinkMock, a.SignalId, b.SignalId);

        timeFake.Advance(TimeSpan.FromMilliseconds(15));
        await scheduler.SetSignalsAsync(secondSinkMock, [b.SignalId, c.SignalId], default);
        timeFake.Advance(TimeSpan.FromMilliseconds(35));

        var first = await ReadPairAsync(firstSinkMock, a.SignalId, b.SignalId);
        var second = await ReadPairAsync(secondSinkMock, c.SignalId, b.SignalId);
        Assert.Equal(b.SubmitInterval * 2, first.Elapsed);
        Assert.Equal(first.Elapsed, second.Elapsed);
        Assert.Equal(first.Samples, second.Samples);
        AssertWindowSamples(start, first.Samples, windowIndex: 1);
    }

    [Fact]
    public async Task DisconnectingSecondSinkPreservesFirstSinkPublications()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var a = CreateWaveform();
        var b = CreateWaveform();
        var c = CreateWaveform();
        var probe = CreateWaveform(110);
        var catalogStub = new SignalCatalogStub(a, b, c, probe);
        var firstSinkMock = new SampleBatchSinkMock(timeFake);
        var secondSinkMock = new SampleBatchSinkMock(timeFake);
        var probeSinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(firstSinkMock, [a.SignalId, b.SignalId], default);
        await scheduler.SetSignalsAsync(secondSinkMock, [b.SignalId, c.SignalId], default);
        await scheduler.SetSignalsAsync(probeSinkMock, [probe.SignalId], default);
        timeFake.Advance(b.SubmitInterval);
        await ReadPairAsync(firstSinkMock, a.SignalId, b.SignalId);
        await ReadPairAsync(secondSinkMock, c.SignalId, b.SignalId);

        await scheduler.SetSignalsAsync(secondSinkMock, [], default);
        timeFake.Advance(b.SubmitInterval);

        var shared = await ReadPairAsync(firstSinkMock, a.SignalId, b.SignalId);
        Assert.Equal(b.SubmitInterval * 2, shared.Elapsed);
        AssertWindowSamples(start, shared.Samples, windowIndex: 1);
        timeFake.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal(probe.SignalId, (await probeSinkMock.ReadBatchAsync()).SignalId);
        Assert.Equal(2, secondSinkMock.BatchCount);
    }

    [Fact]
    public async Task DisconnectingLastSinkDiscardsPendingWindow()
    {
        var timeFake = new FakeTimeProvider();
        var a = CreateWaveform();
        var b = CreateWaveform();
        var probe = CreateWaveform(60);
        var catalogStub = new SignalCatalogStub(a, b, probe);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var probeSinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [a.SignalId, b.SignalId], default);
        await scheduler.SetSignalsAsync(probeSinkMock, [probe.SignalId], default);
        var halfWindow = a.SubmitInterval / 2;
        timeFake.Advance(halfWindow);

        await scheduler.SetSignalsAsync(sinkMock, [], default);
        timeFake.Advance(probe.SubmitInterval - halfWindow);

        Assert.Equal(probe.SignalId, (await probeSinkMock.ReadBatchAsync()).SignalId);
        Assert.Equal(0, sinkMock.BatchCount);
    }

    [Fact]
    public async Task ReplacingSignalsKeepsScheduleForRetainedSignal()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var a = CreateWaveform();
        var b = CreateWaveform();
        var c = CreateWaveform();
        var probe = CreateWaveform(110);
        var catalogStub = new SignalCatalogStub(a, b, c, probe);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var probeSinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [a.SignalId, b.SignalId], default);
        await scheduler.SetSignalsAsync(probeSinkMock, [probe.SignalId], default);
        timeFake.Advance(b.SubmitInterval);
        await ReadPairAsync(sinkMock, a.SignalId, b.SignalId);

        timeFake.Advance(TimeSpan.FromMilliseconds(15));
        await scheduler.SetSignalsAsync(sinkMock, [b.SignalId, c.SignalId], default);
        timeFake.Advance(TimeSpan.FromMilliseconds(35));

        var retained = await ReadPairAsync(sinkMock, c.SignalId, b.SignalId);
        Assert.Equal(b.SubmitInterval * 2, retained.Elapsed);
        AssertWindowSamples(start, retained.Samples, windowIndex: 1);
        timeFake.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Equal(probe.SignalId, (await probeSinkMock.ReadBatchAsync()).SignalId);
        Assert.Equal(4, sinkMock.BatchCount);
    }

    [Fact]
    public Task UnknownSignalIdRejectsEntireReplacement() =>
        AssertReplacementRejectedAsync((b, c) => [b, c, Guid.NewGuid()]);

    private static async Task AssertReplacementRejectedAsync(Func<Guid, Guid, Guid[]> createInvalidIds)
    {
        var timeFake = new FakeTimeProvider();
        var a = CreateWaveform();
        var b = CreateWaveform();
        var c = CreateWaveform();
        var probe = CreateWaveform(60);
        var catalogStub = new SignalCatalogStub(a, b, c, probe);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        var probeSinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [a.SignalId, b.SignalId], default);
        await scheduler.SetSignalsAsync(probeSinkMock, [probe.SignalId], default);
        var invalidIds = createInvalidIds(b.SignalId, c.SignalId);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => scheduler.SetSignalsAsync(sinkMock, invalidIds, default));
        timeFake.Advance(probe.SubmitInterval);

        Assert.Equal(probe.SignalId, (await probeSinkMock.ReadBatchAsync()).SignalId);
        Assert.Equal(2, sinkMock.BatchCount);
        await ReadPairAsync(sinkMock, a.SignalId, b.SignalId);
    }

    [Fact]
    public Task DuplicateSignalIdRejectsEntireReplacement() =>
        AssertReplacementRejectedAsync((b, c) => [b, c, c]);

    [Fact]
    public async Task ReconnectingAfterLastSinkUsesCurrentCatalogWaveform()
    {
        var timeFake = new FakeTimeProvider();
        var start = timeFake.GetUtcNow();
        var waveform = CreateWaveform();
        var catalogStub = new SignalCatalogStub(waveform);
        var sinkMock = new SampleBatchSinkMock(timeFake);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        timeFake.Advance(waveform.SubmitInterval);
        await sinkMock.ReadSubmitWithSamplesAsync();
        timeFake.Advance(TimeSpan.FromMilliseconds(15));

        await scheduler.SetSignalsAsync(sinkMock, [], default);
        catalogStub.Waveforms = [waveform with { Source = new ConstantSourceDefinition(12.5) }];
        timeFake.Advance(TimeSpan.FromMilliseconds(85));
        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        timeFake.Advance(waveform.SubmitInterval);

        var batch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(waveform.SignalId, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(200), batch.Elapsed);
        Assert.Equal(SamplesPerWindow, batch.Samples.Length);
        for (int i = 0; i < batch.Samples.Length; i++)
            AssertSample(batch.Samples[i], start.AddMilliseconds(150 + i * 10));
    }

    [Fact]
    public async Task DisconnectingSinkWaitsForInProgressSubmit()
    {
        var timeFake = new FakeTimeProvider();
        using var allowSubmitToReturn = new ManualResetEventSlim();
        var waveform = CreateWaveform();
        var catalogStub = new SignalCatalogStub(waveform);
        var sinkMock = new SampleBatchSinkMock(timeFake, allowSubmitToReturn);
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake),
            catalogStub);

        await scheduler.SetSignalsAsync(sinkMock, [waveform.SignalId], default);
        Task removal;
        try
        {
            timeFake.Advance(waveform.SubmitInterval);
            Assert.Equal(waveform.SignalId, (await sinkMock.ReadBatchAsync()).SignalId);

            removal = scheduler.SetSignalsAsync(sinkMock, [], default);
            Assert.False(removal.IsCompleted);
        }
        finally
        {
            allowSubmitToReturn.Set();
        }

        await removal.WaitAsync(TestTimeout);
    }

    private static SignalWaveform CreateWaveform(int intervalMilliseconds = SubmitIntervalMs)
    {
        var grid = new SignalGrid(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(10));
        return new SignalWaveform(Guid.NewGuid(), grid, new SawSourceDefinition(Amplitude: 5, Offset: 5),
            TimeSpan.FromMilliseconds(intervalMilliseconds));
    }

    private static async Task<(Guid SignalId, SignalSample[] Samples, TimeSpan Elapsed)> ReadPairAsync(
        SampleBatchSinkMock sinkMock, Guid otherId, Guid selectedId)
    {
        var batches = new[] { await sinkMock.ReadSubmitWithSamplesAsync(), await sinkMock.ReadSubmitWithSamplesAsync() };
        Assert.Single(batches, batch => batch.SignalId == otherId);
        return Assert.Single(batches, batch => batch.SignalId == selectedId);
    }

    private static void AssertSample(SignalSample sample, DateTimeOffset timestamp)
    {
        Assert.Equal(timestamp, sample.SourceTimestamp);
        Assert.Equal(12.5, sample.Value.AsDouble());
    }

    private sealed class SignalCatalogStub(params SignalWaveform[] waveforms) : ISignalCatalog
    {
        public IReadOnlyList<SignalWaveform> Waveforms { get; set; } = waveforms;

        public event Action<IWaveformChangeSet>? WaveformsChanged
        {
            add => throw new NotSupportedException();
            remove => throw new NotSupportedException();
        }

        public Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
            IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalWaveform>>(Waveforms.Where(waveform => signalIds.Contains(waveform.SignalId)).ToArray());

        public Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SignalDefinition>> ResolveAsync(SignalSelection selection,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(Guid signalId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
