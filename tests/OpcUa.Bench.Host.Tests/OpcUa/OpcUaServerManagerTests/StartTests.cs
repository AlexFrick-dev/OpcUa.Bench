using System.Diagnostics;
using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет поведение менеджера при запуске OPC UA-сервера.</para>
/// <para>
/// Менеджер получает аренду конфигурации по ID сервера и передаёт фабрике арендованный снимок.
/// Запущенный сервер подключается к публикациям по ID сигналов из результата фабрики.
/// После подключения команда возвращает снимок статуса <c>Running</c>.
/// </para>
/// <para>
/// При ошибке запуска менеджер освобождает аренду после очистки ресурсов.
/// Принятая команда выполняется до завершения, даже если вызывающий код отменил ожидание.
/// </para>
/// </summary>
public sealed class StartTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    // Проверяет, что менеджер запрашивает аренду конфигурации по ID сервера.
    [Fact]
    public async Task AcquiresConfigurationLeaseForRequestedServer()
    {
        var serverId = Guid.NewGuid();
        var leaseStub = new OpcUaServerConfigurationLeaseStub(CreateConfiguration(serverId));
        var catalogMock = new OpcUaServerCatalogMock(leaseStub);
        var factoryStub = new OpcUaServerFactoryStub(new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []));
        var manager = CreateManager(catalogMock, factoryStub);

        await manager.StartAsync(serverId, default).WaitAsync(TestTimeout);

        Assert.Equal(serverId, Assert.Single(catalogMock.RequestedServerIds));
    }

    // Проверяет, что запуск с отсутствующей конфигурацией завершается исключением до вызова фабрики.
    [Fact]
    public async Task RejectsStartWhenConfigurationDoesNotExist()
    {
        var serverId = Guid.NewGuid();
        var catalogMock = new OpcUaServerCatalogMock(lease: null);
        var factoryMock = new OpcUaServerFactoryMock(new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []));
        var manager = CreateManager(catalogMock, factoryMock);

        await Assert.ThrowsAnyAsync<Exception>(() => manager.StartAsync(serverId, default)).WaitAsync(TestTimeout);

        Assert.Equal(serverId, Assert.Single(catalogMock.RequestedServerIds));
        Assert.Empty(factoryMock.StartConfigurations);
    }

    // Проверяет, что менеджер передаёт фабрике снимок конфигурации из аренды.
    [Fact]
    public async Task StartsServerWithLeasedConfiguration()
    {
        var configuration = CreateConfiguration(Guid.NewGuid()) with
        {
            Port = 4851,
            Selection = new SignalSelection([Guid.NewGuid()], ["Цех.Насосы"])
        };
        var leaseStub = new OpcUaServerConfigurationLeaseStub(configuration);
        var catalogStub = new OpcUaServerCatalogStub(leaseStub);
        var factoryMock = new OpcUaServerFactoryMock(new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []));
        var manager = CreateManager(catalogStub, factoryMock);

        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        Assert.Equal(configuration, Assert.Single(factoryMock.StartConfigurations));
    }

    // Проверяет, что менеджер подключает получателя запущенного сервера по ID сигналов из результата фабрики.
    [Fact]
    public async Task ConnectsStartedServerToSignalsReturnedByFactory()
    {
        var configuration = CreateConfiguration(Guid.NewGuid());
        var catalogStub = new OpcUaServerCatalogStub(new OpcUaServerConfigurationLeaseStub(configuration));
        var serverMock = new OpcUaServerInstanceMock();
        Guid[] signalIds = [Guid.NewGuid(), Guid.NewGuid()];
        var factoryStub = new OpcUaServerFactoryStub(new OpcUaServerStartResult(serverMock, signalIds));
        var schedulerMock = new SignalSchedulerMock();
        var manager = CreateManager(catalogStub, factoryStub, schedulerMock);

        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        var (sink, connectedSignalIds) = Assert.Single(schedulerMock.SetSignalsCalls);
        Assert.Equal(signalIds.Order(), connectedSignalIds.Order());

        var sample = new SignalSample(DateTimeOffset.UnixEpoch, default);
        sink.Submit(signalIds[0], [sample]);

        var (receivedSignalId, receivedSamples) = Assert.Single(serverMock.SubmitCalls);
        Assert.Equal(signalIds[0], receivedSignalId);
        Assert.Equal(sample, Assert.Single(receivedSamples));
    }

    // Проверяет, что при пустом списке ID от фабрики запуск возвращает Running без вызова планировщика.
    [Fact]
    public async Task ReturnsRunningWithoutCallingSchedulerWhenFactoryReturnsNoSignalIds()
    {
        var configuration = CreateConfiguration(Guid.NewGuid());
        var catalogStub = new OpcUaServerCatalogStub(new OpcUaServerConfigurationLeaseStub(configuration));
        var factoryStub = new OpcUaServerFactoryStub(new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []));
        var schedulerMock = new SignalSchedulerMock();
        var manager = CreateManager(catalogStub, factoryStub, schedulerMock);

        var status = await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        Assert.Equal(OpcUaServerState.Running, status.State);
        Assert.Empty(schedulerMock.SetSignalsCalls);
    }

    // Проверяет, что команда возвращает снимок статуса Running после завершения подключения к публикациям.
    [Fact]
    public async Task ReturnsRunningStatusAfterPublicationConnectionCompletes()
    {
        var configuration = CreateConfiguration(Guid.NewGuid());
        var catalogStub = new OpcUaServerCatalogStub(new OpcUaServerConfigurationLeaseStub(configuration));
        var factoryStub = new OpcUaServerFactoryStub(
            new OpcUaServerStartResult(new OpcUaServerInstanceStub(), [Guid.NewGuid()]));
        var connectionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowConnection = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var schedulerStub = new SignalSchedulerStub(cancellationToken =>
        {
            connectionStarted.TrySetResult();
            return allowConnection.Task.WaitAsync(cancellationToken);
        });
        var manager = CreateManager(catalogStub, factoryStub, schedulerStub);

        var start = manager.StartAsync(configuration.Id, default);
        try
        {
            await connectionStarted.Task.WaitAsync(TestTimeout);
            Assert.False(start.IsCompleted);
        }
        finally
        {
            allowConnection.TrySetResult();
        }

        var status = await start.WaitAsync(TestTimeout);
        Assert.Equal(configuration.Id, status.ServerId);
        Assert.Equal(OpcUaServerState.Running, status.State);
    }

    // Проверяет, что при ошибке запуска аренда освобождается после очистки ресурсов.
    [Fact]
    public async Task ReleasesConfigurationLeaseAfterFailedStartCleanup()
    {
        var configuration = CreateConfiguration(Guid.NewGuid());
        var leaseMock = new OpcUaServerConfigurationLeaseMock(configuration);
        var catalogStub = new OpcUaServerCatalogStub(leaseMock);
        var factoryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFactoryCleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryStub = new OpcUaServerFactoryStub(async cancellationToken =>
        {
            factoryStarted.TrySetResult();
            await allowFactoryCleanup.Task.WaitAsync(cancellationToken);
            throw new InvalidOperationException("Фабрика завершила очистку после ошибки запуска.");
        });
        var manager = CreateManager(catalogStub, factoryStub);

        var start = manager.StartAsync(configuration.Id, default);
        try
        {
            await factoryStarted.Task.WaitAsync(TestTimeout);
            Assert.False(leaseMock.Released.IsCompleted);
        }
        finally
        {
            allowFactoryCleanup.TrySetResult();
        }

        await Assert.ThrowsAnyAsync<Exception>(() => start).WaitAsync(TestTimeout);
        Assert.True(leaseMock.Released.IsCompletedSuccessfully);
    }

    // Проверяет, что после отказа планировщика менеджер дожидается освобождения инстанса и затем возвращает аренду.
    [Fact]
    public async Task DisposesStartedServerBeforeReleasingLeaseWhenSchedulerRejectsConnection()
    {
        var configuration = CreateConfiguration(Guid.NewGuid());
        var disposeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposeCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releasedAfterDisposal = false;
        var leaseMock = new OpcUaServerConfigurationLeaseMock(configuration,
            () => releasedAfterDisposal = disposeCompleted.Task.IsCompletedSuccessfully);
        var catalogStub = new OpcUaServerCatalogStub(leaseMock);
        var serverStub = new OpcUaServerInstanceStub(() =>
        {
            disposeStarted.TrySetResult();
            return new ValueTask(disposeCompleted.Task);
        });
        var factoryStub = new OpcUaServerFactoryStub(new OpcUaServerStartResult(serverStub, [Guid.NewGuid()]));
        var schedulerStub = new SignalSchedulerStub(_ =>
            Task.FromException(new ArgumentException("Сигнал недоступен для публикации.")));
        var manager = CreateManager(catalogStub, factoryStub, schedulerStub);

        var start = manager.StartAsync(configuration.Id, default);
        try
        {
            await disposeStarted.Task.WaitAsync(TestTimeout);
            Assert.False(leaseMock.Released.IsCompleted);
            Assert.False(start.IsCompleted);
        }
        finally
        {
            disposeCompleted.TrySetResult();
        }

        await Assert.ThrowsAnyAsync<Exception>(() => start).WaitAsync(TestTimeout);
        Assert.True(leaseMock.Released.IsCompletedSuccessfully);
        Assert.True(releasedAfterDisposal);
    }

    // Проверяет, что принятая команда запуска завершается после отмены ожидания вызывающим кодом.
    [Fact]
    public async Task CompletesAcceptedStartAfterCallerCancelsWait()
    {
        var configuration = CreateConfiguration(Guid.NewGuid());
        var catalogStub = new OpcUaServerCatalogStub(new OpcUaServerConfigurationLeaseStub(configuration));
        var factoryStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFactoryToReturn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryStub = new OpcUaServerFactoryStub(async cancellationToken =>
        {
            factoryStarted.TrySetResult();
            await allowFactoryToReturn.Task.WaitAsync(cancellationToken);
            return new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []);
        });
        var manager = CreateManager(catalogStub, factoryStub);
        using var callerCancellation = new CancellationTokenSource();

        var start = manager.StartAsync(configuration.Id, callerCancellation.Token);
        try
        {
            await factoryStarted.Task.WaitAsync(TestTimeout);
            callerCancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start).WaitAsync(TestTimeout);
        }
        finally
        {
            allowFactoryToReturn.TrySetResult();
        }

        var elapsed = Stopwatch.StartNew();
        var status = manager.GetStatus(configuration.Id);
        while (status?.State != OpcUaServerState.Running && elapsed.Elapsed < TestTimeout)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10));
            status = manager.GetStatus(configuration.Id);
        }

        Assert.Equal(OpcUaServerState.Running, status?.State);
    }

    private static OpcUaServerConfiguration CreateConfiguration(Guid serverId) =>
        new(serverId, 4840, 1000, 128, new SignalSelection([], []));

    private static OpcUaServerManager CreateManager(
        IOpcUaServerCatalog catalog, IOpcUaServerFactory factory, ISignalScheduler? scheduler = null) =>
        new(catalog, factory, scheduler ?? new SignalSchedulerStub(), new ServerFaultChannel(), TimeProvider.System);

    private sealed class OpcUaServerCatalogMock(IOpcUaServerConfigurationLease? lease) : IOpcUaServerCatalog
    {
        public List<Guid> RequestedServerIds { get; } = [];

        public Task<IOpcUaServerConfigurationLease> AcquireAsync(Guid serverId, CancellationToken cancellationToken)
        {
            RequestedServerIds.Add(serverId);
            return lease is null
                ? Task.FromException<IOpcUaServerConfigurationLease>(new KeyNotFoundException())
                : Task.FromResult(lease);
        }
    }

    private sealed class OpcUaServerCatalogStub(IOpcUaServerConfigurationLease lease) : IOpcUaServerCatalog
    {
        public Task<IOpcUaServerConfigurationLease> AcquireAsync(Guid serverId, CancellationToken cancellationToken)
            => Task.FromResult(lease);
    }

    private sealed class OpcUaServerConfigurationLeaseStub(OpcUaServerConfiguration configuration)
        : IOpcUaServerConfigurationLease
    {
        public OpcUaServerConfiguration Configuration => configuration;

        public void Dispose() { }
    }

    private sealed class OpcUaServerConfigurationLeaseMock(OpcUaServerConfiguration configuration,
        Action? onRelease = null)
        : IOpcUaServerConfigurationLease
    {
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public OpcUaServerConfiguration Configuration => configuration;

        public Task Released => released.Task;

        public void Dispose()
        {
            onRelease?.Invoke();
            released.TrySetResult();
        }
    }

    private sealed class OpcUaServerFactoryStub(Func<CancellationToken, Task<OpcUaServerStartResult>> start)
        : IOpcUaServerFactory
    {
        public OpcUaServerFactoryStub(OpcUaServerStartResult result) : this(_ => Task.FromResult(result)) { }

        public Task<OpcUaServerStartResult> StartAsync(
            OpcUaServerConfiguration configuration, CancellationToken cancellationToken) => start(cancellationToken);
    }

    private sealed class OpcUaServerFactoryMock(OpcUaServerStartResult result) : IOpcUaServerFactory
    {
        public List<OpcUaServerConfiguration> StartConfigurations { get; } = [];

        public Task<OpcUaServerStartResult> StartAsync(
            OpcUaServerConfiguration configuration, CancellationToken cancellationToken)
        {
            StartConfigurations.Add(configuration);
            return Task.FromResult(result);
        }
    }

    private sealed class OpcUaServerInstanceStub(Func<ValueTask>? dispose = null) : IOpcUaServerInstance
    {
        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples) { }

        public ValueTask DisposeAsync() => dispose?.Invoke() ?? ValueTask.CompletedTask;
    }

    private sealed class OpcUaServerInstanceMock : IOpcUaServerInstance
    {
        public List<(Guid SignalId, SignalSample[] Samples)> SubmitCalls { get; } = [];

        public void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples) =>
            SubmitCalls.Add((signalId, samples.ToArray()));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SignalSchedulerMock : ISignalScheduler
    {
        public List<(ISampleBatchSink Sink, Guid[] SignalIds)> SetSignalsCalls { get; } = [];

        public Task SetSignalsAsync(ISampleBatchSink sink, IReadOnlyList<Guid> signalIds,
            CancellationToken cancellationToken)
        {
            SetSignalsCalls.Add((sink, signalIds.ToArray()));
            return Task.CompletedTask;
        }
    }

    private sealed class SignalSchedulerStub(Func<CancellationToken, Task>? setSignals = null) : ISignalScheduler
    {
        public Task SetSignalsAsync(ISampleBatchSink sink, IReadOnlyList<Guid> signalIds,
            CancellationToken cancellationToken) => setSignals?.Invoke(cancellationToken) ?? Task.CompletedTask;
    }
}
