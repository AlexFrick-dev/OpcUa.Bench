using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using static OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests.ManagerTestSetup;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет поведение менеджера при остановке OPC UA-сервера.</para>
/// <para>
/// Менеджер отключает получателя от публикаций и дожидается завершения начатых вызовов <c>Submit</c>.
/// Затем он освобождает инстанс сервера, возвращает аренду конфигурации и выдаёт снимок статуса <c>Stopped</c>.
/// Принятая команда выполняется до завершения, даже если вызывающий код отменил ожидание.
/// </para>
/// </summary>
public sealed class StopTests
{
    // Проверяет поведение StopAsync для сервера, который ещё не запускали.
    [Fact]
    public async Task HandlesStopWhenServerHasNotStarted()
    {
        var serverId = Guid.NewGuid();
        var manager = CreateManager();

        var status = await manager.StopAsync(serverId, default).WaitAsync(TestTimeout);

        Assert.Equal(serverId, status.ServerId);
        Assert.Equal(OpcUaServerState.Stopped, status.State);
    }

    // Проверяет, что планировщик получает того же получателя, которого подключили при запуске, с пустым списком ID.
    [Fact]
    public async Task DisconnectsOriginalPublicationSinkByPassingEmptySignalIds()
    {
        var requestedSignals = new[] { Guid.NewGuid() };
        var calls = new List<(ISampleBatchSink Sink, Guid[] SignalIds)>();
        var schedulerMock = new SignalSchedulerMock(calls);
        var configuration = CreateConfiguration();
        var manager = CreateManager(
            new OpcUaServerCatalogStub(_ => new OpcUaServerConfigurationLeaseStub(configuration)),
            new OpcUaServerFactoryStub((_, _) =>
                Task.FromResult(new OpcUaServerStartResult(new OpcUaServerInstanceStub(), requestedSignals))),
            schedulerMock);
        await manager.StartAsync(configuration.Id, default).WaitAsync(TestTimeout);

        await manager.StopAsync(configuration.Id, default).WaitAsync(TestTimeout);

        Assert.Collection(calls,
            connected => Assert.Equal(requestedSignals, connected.SignalIds),
            disconnected =>
            {
                Assert.Same(calls[0].Sink, disconnected.Sink);
                Assert.Empty(disconnected.SignalIds);
            });
    }

    // Проверяет, что освобождение инстанса начинается после отключения получателя и завершения начатых вызовов Submit.
    [Fact]
    public async Task WaitsForPublicationDisconnectionBeforeDisposingServer()
    {
        var disconnectionStarted = CreateSignal();
        var allowDisconnection = CreateSignal();
        var disposalStarted = CreateSignal();
        var schedulerStub = new SignalSchedulerStub((_, ids, _) =>
        {
            if (ids.Count != 0)
                return Task.CompletedTask;

            disconnectionStarted.TrySetResult();
            return allowDisconnection.Task;
        });
        var serverStub = new OpcUaServerInstanceStub(() =>
        {
            disposalStarted.TrySetResult();
            return ValueTask.CompletedTask;
        });
        var (manager, serverId) = await StartServerAsync(serverStub, schedulerStub);

        var stop = manager.StopAsync(serverId, default);
        try
        {
            await disconnectionStarted.Task.WaitAsync(TestTimeout);
            Assert.False(disposalStarted.Task.IsCompleted);
        }
        finally
        {
            allowDisconnection.TrySetResult();
        }

        await stop.WaitAsync(TestTimeout);
        Assert.True(disposalStarted.Task.IsCompletedSuccessfully);
    }

    // Проверяет, что менеджер вызывает DisposeAsync у инстанса и дожидается завершения.
    [Fact]
    public async Task AwaitsServerDisposal()
    {
        var disposalStarted = CreateSignal();
        var allowDisposal = CreateSignal();
        var serverStub = new OpcUaServerInstanceStub(() =>
        {
            disposalStarted.TrySetResult();
            return new ValueTask(allowDisposal.Task);
        });
        var (manager, serverId) = await StartServerAsync(serverStub);

        var stop = manager.StopAsync(serverId, default);
        try
        {
            await disposalStarted.Task.WaitAsync(TestTimeout);
            Assert.False(stop.IsCompleted);
        }
        finally
        {
            allowDisposal.TrySetResult();
        }

        await stop.WaitAsync(TestTimeout);
    }

    // Проверяет, что менеджер возвращает аренду конфигурации после освобождения инстанса.
    [Fact]
    public async Task ReleasesConfigurationLeaseAfterServerDisposal()
    {
        var disposalStarted = CreateSignal();
        var allowDisposal = CreateSignal();
        var serverStub = new OpcUaServerInstanceStub(() =>
        {
            disposalStarted.TrySetResult();
            return new ValueTask(allowDisposal.Task);
        });
        var leaseMock = new OpcUaServerConfigurationLeaseMock(CreateConfiguration());
        var (manager, serverId) = await StartServerAsync(serverStub, lease: leaseMock);

        var stop = manager.StopAsync(serverId, default);
        try
        {
            await disposalStarted.Task.WaitAsync(TestTimeout);
            Assert.False(leaseMock.Released.IsCompleted);
        }
        finally
        {
            allowDisposal.TrySetResult();
        }

        await stop.WaitAsync(TestTimeout);
        Assert.True(leaseMock.Released.IsCompletedSuccessfully);
    }

    // Проверяет, что команда возвращает снимок статуса Stopped после возврата аренды.
    [Fact]
    public async Task ReturnsStoppedStatusAfterConfigurationLeaseIsReleased()
    {
        var releaseStarted = CreateSignal();
        var allowRelease = CreateSignal();
        var leaseMock = new OpcUaServerConfigurationLeaseMock(CreateConfiguration(), () =>
        {
            releaseStarted.TrySetResult();
            allowRelease.Task.WaitAsync(TestTimeout).GetAwaiter().GetResult();
        });
        var (manager, serverId) = await StartServerAsync(new OpcUaServerInstanceStub(), lease: leaseMock);

        var stop = Task.Run(() => manager.StopAsync(serverId, default));
        try
        {
            await releaseStarted.Task.WaitAsync(TestTimeout);
            Assert.False(stop.IsCompleted);
        }
        finally
        {
            allowRelease.TrySetResult();
        }

        var status = await stop.WaitAsync(TestTimeout);
        Assert.Equal(serverId, status.ServerId);
        Assert.Equal(OpcUaServerState.Stopped, status.State);
        Assert.True(leaseMock.Released.IsCompletedSuccessfully);
    }

    // Проверяет, что принятая команда остановки завершается после отмены ожидания вызывающим кодом.
    [Fact]
    public async Task CompletesAcceptedStopAfterCallerCancelsWait()
    {
        var disconnectionStarted = CreateSignal();
        var allowDisconnection = CreateSignal();
        var schedulerStub = new SignalSchedulerStub((_, ids, cancellationToken) =>
        {
            if (ids.Count != 0)
                return Task.CompletedTask;

            disconnectionStarted.TrySetResult();
            return allowDisconnection.Task.WaitAsync(cancellationToken);
        });
        var leaseMock = new OpcUaServerConfigurationLeaseMock(CreateConfiguration());
        var (manager, serverId) = await StartServerAsync(new OpcUaServerInstanceStub(), schedulerStub, leaseMock);
        using var callerCancellation = new CancellationTokenSource();

        var stop = manager.StopAsync(serverId, callerCancellation.Token);
        try
        {
            await disconnectionStarted.Task.WaitAsync(TestTimeout);
            callerCancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stop).WaitAsync(TestTimeout);
        }
        finally
        {
            allowDisconnection.TrySetResult();
        }

        await leaseMock.Released.WaitAsync(TestTimeout);
        await WaitForStateAsync(manager, serverId, OpcUaServerState.Stopped);
    }
}
