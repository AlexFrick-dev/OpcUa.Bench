using Microsoft.Extensions.Time.Testing;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.SignalSchedulerTests;

/// <summary>
/// При изменении шага планировщик сохраняет отсчёты до входа в ApplyAsync.
/// С момента вызова действует новая сетка с началом в момент запуска приложения.
/// При смене периода фаза по обе стороны границы отсчитывается от запуска приложения.
/// После смены интервала передачи текущее окно завершается в прежний срок.
/// Следующее окно заканчивается на первой отметке новой сетки строго после этого срока.
/// При нескольких изменениях за окно действует только последний принятый интервал.
/// </summary>
public sealed class TimingChangeTests : SchedulerTestBase
{
    private readonly FakeTimeProvider timeFake = new();
    private readonly DateTimeOffset start;
    private readonly SampleBatchSinkMock sinkMock;

    public TimingChangeTests()
    {
        start = timeFake.GetUtcNow();
        sinkMock = new SampleBatchSinkMock(timeFake);
    }

    [Fact]
    public async Task SampleStepChangeSwitchesGridsAtApplyTime()
    {
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake), catalogStub);
        await PublishFirstWindowAsync(scheduler);

        var updatedWaveform = ToWaveform(signal) with
        {
            Grid = new SignalGrid(signal.Grid.Period, TimeSpan.FromMilliseconds(20))
        };
        await ChangeTimingAsync(catalogStub, atMs: 75, updatedWaveform);

        await AssertBatchAsync(100, (50, 5), (60, 6), (70, 7), (80, 8));
        await AssertBatchAsync(150, (100, 0), (120, 2), (140, 4));
        Assert.Equal(3, sinkMock.BatchCount);
    }

    [Fact]
    public async Task PeriodChangeUsesApplicationStartForBothPhases()
    {
        var catalogStub = new SignalCatalogStub(ToWaveform(signal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake), catalogStub);
        await PublishFirstWindowAsync(scheduler);

        var updatedWaveform = ToWaveform(signal) with
        {
            Grid = new SignalGrid(TimeSpan.FromMilliseconds(200), signal.Grid.SampleStep)
        };
        await ChangeTimingAsync(catalogStub, atMs: 75, updatedWaveform);

        await AssertBatchAsync(100, (50, 5), (60, 6), (70, 7), (80, 4), (90, 4.5));
        await AssertBatchAsync(150, (100, 5), (110, 5.5), (120, 6), (130, 6.5), (140, 7));
        await AssertBatchAsync(200, (150, 7.5), (160, 8), (170, 8.5), (180, 9), (190, 9.5));
        await AssertBatchAsync(250, (200, 0), (210, 0.5), (220, 1), (230, 1.5), (240, 2));
        Assert.Equal(5, sinkMock.BatchCount);
    }

    [Fact]
    public async Task SubmitIntervalChangeFinishesCurrentWindowBeforeSwitchingGrids()
    {
        var controlSignal = CreateSecondSignal(TimeSpan.FromMilliseconds(159));
        var catalogStub = new SignalCatalogStub(ToWaveform(signal), ToWaveform(controlSignal));
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake), catalogStub);
        var controlSinkMock = new SampleBatchSinkMock(timeFake);
        await scheduler.SetSignalsAsync(controlSinkMock, [controlSignal.Id], default);
        await PublishFirstWindowAsync(scheduler);

        var updatedWaveform = ToWaveform(signal) with { SubmitInterval = TimeSpan.FromMilliseconds(80) };
        await ChangeTimingAsync(catalogStub, atMs: 75, updatedWaveform);
        await AssertBatchAsync(100, (50, 5), (60, 6), (70, 7), (80, 8), (90, 9));

        // Контрольный сигнал подтверждает, что прежний срок 150 мс уже прошёл.
        timeFake.SetUtcNow(start.AddMilliseconds(159));
        Assert.Equal(controlSignal.Id, (await controlSinkMock.ReadSubmitAsync()).SignalId);
        Assert.Equal(2, sinkMock.BatchCount);

        await AssertBatchAsync(160, (100, 0), (110, 1), (120, 2), (130, 3), (140, 4), (150, 5));
        await AssertBatchAsync(240, (160, 6), (170, 7), (180, 8), (190, 9), (200, 0), (210, 1), (220, 2), (230, 3));
        Assert.Equal(4, sinkMock.BatchCount);
    }

    [Fact]
    public async Task LastSubmitIntervalChangeInWindowDeterminesNextDeadlines()
    {
        await using var scheduler = new SignalScheduler(new SampleSourceFactory(), new PublicationClock(timeFake));
        await PublishFirstWindowAsync(scheduler);

        await ChangeTimingAsync(scheduler, atMs: 65, intervalMs: 80);
        await ChangeTimingAsync(scheduler, atMs: 85, intervalMs: 60);

        await AssertBatchAsync(100, (50, 5), (60, 6), (70, 7), (80, 8), (90, 9));
        await AssertBatchAsync(120, (100, 0), (110, 1));
        await AssertBatchAsync(180, (120, 2), (130, 3), (140, 4), (150, 5), (160, 6), (170, 7));
        await AssertBatchAsync(240, (180, 8), (190, 9), (200, 0), (210, 1), (220, 2), (230, 3));
        Assert.Equal(5, sinkMock.BatchCount);
    }

    private async Task PublishFirstWindowAsync(ISignalScheduler scheduler)
    {
        await scheduler.SetSignalsAsync(sinkMock, [signal.Id], default);
        await AssertBatchAsync(50, (0, 0), (10, 1), (20, 2), (30, 3), (40, 4));
    }

    private async Task ChangeTimingAsync(ISignalScheduler scheduler, int atMs, SignalGrid? grid = null,
        int? intervalMs = null)
    {
        var interval = intervalMs.HasValue ? TimeSpan.FromMilliseconds(intervalMs.Value) : signal.SubmitInterval;
        var updated = new SignalDefinition(signal.Id, signal.Name, grid ?? signal.Grid, interval, signal.Source);
        timeFake.SetUtcNow(start.AddMilliseconds(atMs));
        await scheduler.ApplyAsync([new SignalPublication(updated, [sinkMock])], default);
        Assert.Equal(1, sinkMock.BatchCount);
    }

    private async Task ChangeTimingAsync(SignalCatalogStub catalogStub, int atMs, SignalWaveform waveform)
    {
        timeFake.SetUtcNow(start.AddMilliseconds(atMs));
        catalogStub.RaiseWaveformsChanged(new WaveformChangeSetStub(waveform));
        await AssertBatchCountAsync(1);
    }

    private async Task AssertBatchCountAsync(int expected)
    {
        await Task.Yield();
        Assert.Equal(expected, sinkMock.BatchCount);
    }

    private static SignalWaveform ToWaveform(SignalDefinition definition) =>
        new(definition.Id, definition.Grid, definition.Source, definition.SubmitInterval);

    private async Task AssertBatchAsync(int atMs, params (int TimestampMs, double Value)[] expected)
    {
        timeFake.SetUtcNow(start.AddMilliseconds(atMs));
        var batch = await sinkMock.ReadSubmitWithSamplesAsync();
        Assert.Equal(signal.Id, batch.SignalId);
        Assert.Equal(TimeSpan.FromMilliseconds(atMs), batch.Elapsed);
        Assert.Equal(expected.Length, batch.Samples.Length);
        Assert.All(batch.Samples, (sample, i) =>
        {
            Assert.Equal(start.AddMilliseconds(expected[i].TimestampMs), sample.SourceTimestamp);
            Assert.Equal(expected[i].Value, sample.Value.AsDouble(), 8);
        });
    }

    private sealed class SignalCatalogStub(params SignalWaveform[] waveforms) : ISignalCatalog
    {
        private Action<IWaveformChangeSet>? waveformsChanged;

        public event Action<IWaveformChangeSet>? WaveformsChanged
        {
            add => waveformsChanged += value;
            remove => waveformsChanged -= value;
        }

        public Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
            IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalWaveform>>(
                waveforms.Where(waveform => signalIds.Contains(waveform.SignalId)).ToArray());

        public void RaiseWaveformsChanged(IWaveformChangeSet changeSet) => waveformsChanged?.Invoke(changeSet);

        public Task<IReadOnlyList<SignalDefinition>> GetAllAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<SignalDefinition>> ResolveAsync(SignalSelection selection, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveAsync(SignalDefinition signal, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(Guid signalId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class WaveformChangeSetStub(SignalWaveform waveform) : IWaveformChangeSet
    {
        public IReadOnlyList<Guid> SignalIds { get; } = [waveform.SignalId];

        public IReadOnlyList<SignalWaveform> GetWaveforms(IReadOnlyList<Guid> signalIds) =>
            signalIds.Contains(waveform.SignalId) ? [waveform] : [];
    }
}
