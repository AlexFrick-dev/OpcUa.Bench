using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using static OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests.ManagerTestSetup;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет поведение менеджера при перезапуске OPC UA-сервера.</para>
/// <para>
/// Менеджер останавливает прежний инстанс и возвращает его аренду, затем запускает новый инстанс
/// с актуальным снимком сохранённой конфигурации. После подключения к публикациям команда возвращает
/// снимок статуса <c>Running</c>. Принятая команда выполняется до завершения, даже если вызывающий код отменил ожидание.
/// </para>
/// </summary>
public sealed class RestartTests
{
    // Проверяет, что менеджер запрашивает новую аренду после остановки прежнего инстанса и возврата его аренды.
    [Fact]
    public async Task WaitsForPreviousServerToStopAndReleaseLeaseBeforeAcquiringNewLease()
    {
        var configuration = CreateConfiguration();
        var disposalStarted = CreateSignal();
        var allowDisposal = CreateSignal();
        var originalStub = new OpcUaServerInstanceStub(() =>
        {
            disposalStarted.TrySetResult();
            return new ValueTask(allowDisposal.Task);
        });
        var originalLeaseMock = new OpcUaServerConfigurationLeaseMock(configuration);
        var replacementLeaseStub = new OpcUaServerConfigurationLeaseStub(configuration);
        var acquisitionCount = 0;
        var catalogMock = new OpcUaServerCatalogMock(_ =>
        {
            if (Interlocked.Increment(ref acquisitionCount) == 1)
                return originalLeaseMock;

            Assert.True(originalLeaseMock.Released.IsCompletedSuccessfully);
            return replacementLeaseStub;
        });
        var manager = CreateRestartManager(
            catalogMock, new OpcUaServerStartResult(originalStub, []),
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []));
        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        var restart = manager.RestartAsync(configuration.Id, default);
        try
        {
            await disposalStarted.Task.WaitAsync(TestTimeout);
            Assert.Equal(1, Volatile.Read(ref acquisitionCount));
        }
        finally
        {
            allowDisposal.TrySetResult();
        }

        await restart.WaitAsync(TestTimeout);
        Assert.Equal(2, acquisitionCount);
    }

    // Проверяет, что менеджер получает новую аренду по тому же ID сервера и передаёт фабрике актуальный снимок.
    [Fact]
    public async Task StartsReplacementServerWithCurrentSavedConfiguration()
    {
        var original = CreateConfiguration();
        var saved = original;
        var replacement = original with { Port = 4851 };
        var requestedIds = new List<Guid>();
        var catalogMock = new OpcUaServerCatalogMock(serverId =>
        {
            requestedIds.Add(serverId);
            return new OpcUaServerConfigurationLeaseStub(saved);
        });
        var configurations = new List<OpcUaServerConfiguration>();
        var factoryMock = new OpcUaServerFactoryMock(configuration =>
        {
            configurations.Add(configuration);
            return new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []);
        });
        var manager = CreateManager(catalogMock, factoryMock);
        await manager.StartAsync(original.Id, default).WaitAsync(TestTimeout);
        saved = replacement;

        await manager.RestartAsync(original.Id, default).WaitAsync(TestTimeout);

        Assert.Equal([original.Id, original.Id], requestedIds);
        Assert.Equal([original, replacement], configurations);
    }

    // Проверяет, что менеджер подключает новый инстанс к публикациям по ID сигналов из нового результата фабрики.
    [Fact]
    public async Task ConnectsReplacementServerToSignalsReturnedByFactory()
    {
        var configuration = CreateConfiguration();
        var originalIds = new[] { Guid.NewGuid() };
        var replacementIds = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var replacementMock = new OpcUaServerInstanceMock();
        var calls = new List<(ISampleBatchSink Sink, Guid[] SignalIds)>();
        var manager = CreateRestartManager(
            CreateCatalogStub(configuration),
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), originalIds),
            new OpcUaServerStartResult(replacementMock, replacementIds),
            new SignalSchedulerMock(calls));
        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);
        var originalSink = Assert.Single(calls).Sink;

        await manager.RestartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        var replacementCall = Assert.Single(calls, call => call.SignalIds.Contains(replacementIds[0]));
        Assert.NotSame(originalSink, replacementCall.Sink);
        Assert.Equal(replacementIds.Order(), replacementCall.SignalIds.Order());
        var sample = new SignalSample(DateTimeOffset.UnixEpoch, default);
        replacementCall.Sink.Submit(replacementIds[0], [sample]);

        var (signalId, samples) = Assert.Single(replacementMock.Submissions);
        Assert.Equal(replacementIds[0], signalId);
        Assert.Equal(sample, Assert.Single(samples));
    }

    // Проверяет, что команда возвращает снимок статуса Running после подключения нового инстанса.
    [Fact]
    public async Task ReturnsRunningStatusAfterReplacementServerConnectsToPublications()
    {
        var configuration = CreateConfiguration();
        var connectionStarted = CreateSignal();
        var allowConnection = CreateSignal();
        var schedulerStub = new SignalSchedulerStub((_, _, _) =>
        {
            connectionStarted.TrySetResult();
            return allowConnection.Task;
        });
        var manager = CreateRestartManager(
            CreateCatalogStub(configuration),
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []),
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), [Guid.NewGuid()]),
            schedulerStub);
        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        var restart = manager.RestartAsync(configuration.Id, default);
        try
        {
            await connectionStarted.Task.WaitAsync(TestTimeout);
            Assert.False(restart.IsCompleted);
        }
        finally
        {
            allowConnection.TrySetResult();
        }

        var status = await restart.WaitAsync(TestTimeout);
        Assert.Equal(configuration.Id, status.ServerId);
        Assert.Equal(OpcUaServerState.Running, status.State);
    }

    // Проверяет, что принятая команда перезапуска завершается после отмены ожидания вызывающим кодом.
    [Fact]
    public async Task CompletesAcceptedRestartAfterCallerCancelsWait()
    {
        var configuration = CreateConfiguration();
        var connectionStarted = CreateSignal();
        var allowConnection = CreateSignal();
        var schedulerStub = new SignalSchedulerStub((_, _, cancellationToken) =>
        {
            connectionStarted.TrySetResult();
            return allowConnection.Task.WaitAsync(cancellationToken);
        });
        var manager = CreateRestartManager(
            CreateCatalogStub(configuration),
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []),
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), [Guid.NewGuid()]),
            schedulerStub);
        var originalStatus = await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);
        using var callerCancellation = new CancellationTokenSource();

        var restart = manager.RestartAsync(configuration.Id, callerCancellation.Token);
        try
        {
            await connectionStarted.Task.WaitAsync(TestTimeout);
            callerCancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => restart).WaitAsync(TestTimeout);
        }
        finally
        {
            allowConnection.TrySetResult();
        }

        var replacementStatus = await WaitForStateAsync(manager, configuration.Id, OpcUaServerState.Running);
        Assert.NotSame(originalStatus, replacementStatus);
    }

    private static OpcUaServerManager CreateRestartManager(
        IOpcUaServerCatalog catalog,
        OpcUaServerStartResult original,
        OpcUaServerStartResult replacement,
        ISignalScheduler? scheduler = null)
    {
        var results = new Queue<OpcUaServerStartResult>([original, replacement]);
        var factoryStub = new OpcUaServerFactoryStub((_, _) => Task.FromResult(results.Dequeue()));
        return CreateManager(catalog, factoryStub, scheduler);
    }

    private static IOpcUaServerCatalog CreateCatalogStub(OpcUaServerConfiguration configuration) =>
        new OpcUaServerCatalogStub(_ => new OpcUaServerConfigurationLeaseStub(configuration));
}
