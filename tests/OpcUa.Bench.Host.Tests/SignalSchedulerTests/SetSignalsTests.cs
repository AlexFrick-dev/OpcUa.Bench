using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// При назначении сигнала по ID планировщик публикует первую пачку по настройкам из каталога.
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

    private static void AssertSample(SignalSample sample, DateTimeOffset timestamp)
    {
        Assert.Equal(timestamp, sample.SourceTimestamp);
        Assert.Equal(12.5, sample.Value.AsDouble());
    }

    private sealed class SignalCatalogStub(SignalWaveform waveform) : ISignalCatalog
    {
        public event Action<IWaveformChangeSet>? WaveformsChanged
        {
            add => throw new NotSupportedException();
            remove => throw new NotSupportedException();
        }

        public Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
            IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalWaveform>>(signalIds.Contains(waveform.SignalId) ? [waveform] : []);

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
