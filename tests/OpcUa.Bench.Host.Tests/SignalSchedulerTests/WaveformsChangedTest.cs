using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// Проверяет реакцию планировщика на событие WaveformsChanged каталога.
///
/// При событии планировщик выбирает активные сигналы, запрашивает их формы одним пакетом и применяет изменения к публикации.
/// Если в событии нет активных сигналов, планировщик пропускает его.
/// </summary>
public sealed class WaveformsChangedTest : SchedulerTestBase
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

    private static SignalWaveform ToWaveform(SignalDefinition definition) =>
        new(definition.Id, definition.Grid, definition.Source, definition.SubmitInterval);

    private static SignalWaveform WithOffset(SignalWaveform waveform, double offset) =>
        waveform with { Source = new SawSourceDefinition(Amplitude: 5, Offset: offset) };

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
}
