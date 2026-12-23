using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// При запуске и остановке сервера ServerPublications передаёт планировщику
/// только сигналы этого сервера одним вызовом ApplyAsync.
/// При запуске сервер добавляется в список получателей каждого своего сигнала,
/// при остановке исключается из него. Остальные получатели сохраняются.
/// Если получателей больше нет, сигнал передаётся с пустым списком.
/// </summary>
public sealed class ServerPublicationsTests
{
    private readonly SignalSchedulerMock schedulerMock = new();
    private readonly SampleBatchSinkStub firstSinkStub = new();
    private readonly SampleBatchSinkStub secondSinkStub = new();
    private readonly SignalDefinition signalA = Signal("A");
    private readonly SignalDefinition signalB = Signal("B");
    private readonly SignalDefinition signalC = Signal("C");
    private readonly ServerPublications publications;

    public ServerPublicationsTests() => publications = new ServerPublications(schedulerMock);

    [Fact]
    public async Task StartingFirstServerAppliesAllItsSignalsInOneBatch()
    {
        await publications.SetSignalsAsync(firstSinkStub, [signalA, signalB], default);

        AssertAppliedInOneBatch(
            (signalA, [firstSinkStub]),
            (signalB, [firstSinkStub]));
    }

    [Fact]
    public async Task StartingSecondServerKeepsBothRecipientsForSharedSignal()
    {
        await publications.SetSignalsAsync(firstSinkStub, [signalA, signalB], default);
        schedulerMock.ApplyCalls.Clear();

        await publications.SetSignalsAsync(secondSinkStub, [signalB, signalC], default);

        AssertAppliedInOneBatch(
            (signalB, [firstSinkStub, secondSinkStub]),
            (signalC, [secondSinkStub]));
    }

    [Fact]
    public async Task StoppingSecondServerRemovesItFromBothSharedAndExclusiveSignals()
    {
        await publications.SetSignalsAsync(firstSinkStub, [signalA, signalB], default);
        await publications.SetSignalsAsync(secondSinkStub, [signalB, signalC], default);
        schedulerMock.ApplyCalls.Clear();

        await publications.SetSignalsAsync(secondSinkStub, [], default);

        AssertAppliedInOneBatch(
            (signalB, [firstSinkStub]),
            (signalC, []));
    }

    [Fact]
    public async Task StoppingLastServerClearsRecipientsForAllItsSignals()
    {
        await publications.SetSignalsAsync(firstSinkStub, [signalA, signalB], default);
        await publications.SetSignalsAsync(secondSinkStub, [signalB, signalC], default);
        await publications.SetSignalsAsync(secondSinkStub, [], default);
        schedulerMock.ApplyCalls.Clear();

        await publications.SetSignalsAsync(firstSinkStub, [], default);

        AssertAppliedInOneBatch(
            (signalA, []),
            (signalB, []));
    }

    private void AssertAppliedInOneBatch(params (SignalDefinition Signal, ISampleBatchSink[] Sinks)[] expected)
    {
        var batch = Assert.Single(schedulerMock.ApplyCalls);
        Assert.Equal(expected.Length, batch.Count);
        foreach (var (signal, sinks) in expected)
        {
            var publication = Assert.Single(batch, p => p.Signal == signal);
            Assert.Equal(sinks.Length, publication.Sinks.Count);
            foreach (var sink in sinks)
                Assert.Contains(publication.Sinks, actual => ReferenceEquals(actual, sink));
        }
    }

    private static SignalDefinition Signal(string name) =>
        new(Guid.NewGuid(), SignalName.Parse(name),
            new SignalGrid(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10)),
            TimeSpan.FromMilliseconds(50), new ConstantSourceDefinition(1));

    private sealed class SignalSchedulerMock : ISignalScheduler
    {
        public List<IReadOnlyList<SignalPublication>> ApplyCalls { get; } = [];

        public Task SetSignalsAsync(
            ISampleBatchSink sink, IReadOnlyList<Guid> signalIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ApplyAsync(IReadOnlyList<SignalPublication> publications, CancellationToken cancellationToken)
        {
            ApplyCalls.Add(publications);
            return Task.CompletedTask;
        }
    }

    private sealed class SampleBatchSinkStub : ISampleBatchSink
    {
        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples) =>
            throw new NotSupportedException();
    }
}
