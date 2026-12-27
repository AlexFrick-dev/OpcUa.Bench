using System.Threading.Channels;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Scheduling.SignalSchedulerTests;

/// <summary>Общие сигналы, тестовые двойники и проверки опубликованных отсчётов.</summary>
public abstract class SchedulerTestBase
{
    private protected const int SubmitIntervalMs = 50;
    private const int SampleStepMs = 10;
    private protected const int SamplesPerWindow = SubmitIntervalMs / SampleStepMs;
    private protected static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    private protected readonly SignalDefinition signal = new(Guid.NewGuid(), SignalName.Parse("Ток"),
        new SignalGrid(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(SampleStepMs)),
        TimeSpan.FromMilliseconds(SubmitIntervalMs), new SawSourceDefinition(Amplitude: 5, Offset: 5));

    private protected SignalDefinition CreateSecondSignal(TimeSpan submitInterval, SignalSourceDefinition? source = null) =>
        new(Guid.NewGuid(), SignalName.Parse("Напряжение"), signal.Grid, submitInterval, source ?? signal.Source);

    private protected static SignalWaveform CreateWaveformFromDefinition(SignalDefinition signal) =>
        new(signal.Id, signal.Grid, signal.Source, signal.SubmitInterval);

    private protected async Task AssertSecondWindowPublishedAsync(DateTimeOffset start, IEnumerable<SampleBatchSinkMock> sinkMocks)
    {
        foreach (var sinkMock in sinkMocks)
        {
            var batch = await sinkMock.ReadSubmitWithSamplesAsync();
            Assert.Equal(signal.Id, batch.SignalId);
            Assert.Equal(signal.SubmitInterval * 2, batch.Elapsed);
            AssertWindowSamples(start, batch.Samples, windowIndex: 1);
        }
    }

    private protected static void AssertWindowSamples(DateTimeOffset start, SignalSample[] samples, int windowIndex,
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

    private protected sealed class SignalCatalogSchedulerStub(params SignalWaveform[] waveforms) : ISignalCatalog
    {
        public IReadOnlyList<SignalWaveform> Waveforms { get; set; } = waveforms;

        public event Action<IWaveformChangeSet>? WaveformsChanged
        {
            add { }
            remove { }
        }

        public Task<IReadOnlyList<SignalWaveform>> GetWaveformsAsync(
            IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalWaveform>>(
                Waveforms.Where(waveform => signalIds.Contains(waveform.SignalId)).ToArray());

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

    private protected sealed class SampleSourceFactorySpy(Guid? failOnCreateFor = null,
        Action<SignalDefinition>? onCreate = null, Action<SignalWaveform>? onCreateWaveform = null)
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

        public ISampleSource Create(SignalWaveform waveform)
        {
            onCreateWaveform?.Invoke(waveform);
            if (waveform.SignalId == failOnCreateFor)
            {
                CreateCalls.Add((waveform.SignalId, null));
                throw new InvalidOperationException("Ошибка создания источника сигнала.");
            }

            var sourceSpy = new SampleSourceSpy(factory.Create(waveform));
            CreateCalls.Add((waveform.SignalId, sourceSpy));
            return sourceSpy;
        }

        public IEnumerable<long> GetValueCallsFor(Guid signalId) =>
            CreateCalls.Where(call => call.SignalId == signalId)
                .SelectMany(call => call.SourceSpy?.GetValueCalls ?? []);
    }

    private protected sealed class SampleSourceSpy(ISampleSource source) : ISampleSource
    {
        public List<long> GetValueCalls { get; } = [];

        public SignalValue GetValue(long sampleIndex)
        {
            GetValueCalls.Add(sampleIndex);
            return source.GetValue(sampleIndex);
        }
    }

    private protected sealed class SampleBatchSinkMock(TimeProvider time, ManualResetEventSlim? allowSubmitToReturn = null)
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
