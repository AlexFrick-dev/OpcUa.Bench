using System.Collections.Concurrent;
using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Scheduling;
using static OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests.ManagerTestSetup;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет освобождение ресурсов менеджера через <c>DisposeAsync</c>.</para>
/// <para>
/// Менеджер отключает получателей всех работающих серверов. Для каждого инстанса он дожидается
/// завершения начатых вызовов <c>Submit</c>, освобождает инстанс и затем возвращает аренду конфигурации.
/// Освобождение менеджера завершается после освобождения всех инстансов и аренд.
/// </para>
/// </summary>
public sealed class DisposeTests
{
    // Проверяет, что менеджер отключает от планировщика получателей всех работающих серверов.
    [Fact]
    public async Task DisconnectsPublicationSinksForAllRunningServers()
    {
        var firstLeaseStub = new OpcUaServerConfigurationLeaseStub(CreateConfiguration());
        var secondLeaseStub = new OpcUaServerConfigurationLeaseStub(CreateConfiguration());
        var calls = new List<(ISampleBatchSink Sink, Guid[] SignalIds)>();
        var manager = await StartServersAsync(new SignalSchedulerMock(calls),
            (firstLeaseStub, new OpcUaServerInstanceStub()),
            (secondLeaseStub, new OpcUaServerInstanceStub()));
        var connected = calls.Where(call => call.SignalIds.Length != 0).Select(call => call.Sink).ToArray();

        await manager.DisposeAsync().AsTask().WaitAsync(TestTimeout);

        var disconnected = calls.Where(call => call.SignalIds.Length == 0).Select(call => call.Sink).ToArray();
        Assert.Equal(2, connected.Length);
        Assert.Equal(2, disconnected.Length);
        Assert.All(connected, sink => Assert.Single(disconnected, actual => ReferenceEquals(actual, sink)));
    }

    // Проверяет, что менеджер дожидается завершения начатых вызовов Submit перед освобождением каждого инстанса.
    [Fact]
    public async Task WaitsForInFlightSubmissionsBeforeDisposingEachServer()
    {
        using var submissionsStarted = new SemaphoreSlim(0);
        var allowSubmissions = CreateSignal();
        var disconnectionStarted = CreateSignal();
        var submissions = new ConcurrentDictionary<ISampleBatchSink, Task>();
        var disposalCount = 0;
        var schedulerStub = new SignalSchedulerStub((sink, ids, _) =>
        {
            if (ids.Count == 0)
            {
                disconnectionStarted.TrySetResult();
                return submissions[sink];
            }

            submissions[sink] = Task.Run(() =>
                sink.Submit(ids[0], [new SignalSample(DateTimeOffset.UnixEpoch, default)]));
            return Task.CompletedTask;
        });

        OpcUaServerInstanceStub CreateServerStub()
        {
            var submissionFinished = false;
            return new OpcUaServerInstanceStub(
                dispose: () =>
                {
                    Assert.True(submissionFinished);
                    Interlocked.Increment(ref disposalCount);
                    return ValueTask.CompletedTask;
                },
                submit: () =>
                {
                    submissionsStarted.Release();
                    allowSubmissions.Task.WaitAsync(TestTimeout).GetAwaiter().GetResult();
                    submissionFinished = true;
                });
        }

        Task? disposal = null;
        try
        {
            var manager = await StartServersAsync(schedulerStub,
                (new OpcUaServerConfigurationLeaseStub(CreateConfiguration()), CreateServerStub()),
                (new OpcUaServerConfigurationLeaseStub(CreateConfiguration()), CreateServerStub()));
            Assert.True(await submissionsStarted.WaitAsync(TestTimeout));
            Assert.True(await submissionsStarted.WaitAsync(TestTimeout));

            disposal = manager.DisposeAsync().AsTask();
            await disconnectionStarted.Task.WaitAsync(TestTimeout);
            Assert.Equal(0, Volatile.Read(ref disposalCount));
        }
        finally
        {
            allowSubmissions.TrySetResult();
        }

        await disposal.WaitAsync(TestTimeout);
        Assert.Equal(2, disposalCount);
    }

    // Проверяет, что аренда каждого сервера возвращается после освобождения соответствующего инстанса.
    [Fact]
    public async Task ReleasesEachConfigurationLeaseAfterItsServerIsDisposed()
    {
        var disposalStarted = CreateSignal();
        var allowDisposal = CreateSignal();

        (OpcUaServerConfigurationLeaseMock Lease, OpcUaServerInstanceStub Server) CreateServer()
        {
            var disposed = CreateSignal();
            var leaseMock = new OpcUaServerConfigurationLeaseMock(CreateConfiguration(),
                () => Assert.True(disposed.Task.IsCompletedSuccessfully));
            var serverStub = new OpcUaServerInstanceStub(async () =>
            {
                disposalStarted.TrySetResult();
                await allowDisposal.Task;
                disposed.TrySetResult();
            });
            return (leaseMock, serverStub);
        }

        var first = CreateServer();
        var second = CreateServer();
        var schedulerStub = new SignalSchedulerStub((_, _, _) => Task.CompletedTask);
        var manager = await StartServersAsync(schedulerStub, first, second);

        var disposal = manager.DisposeAsync().AsTask();
        try
        {
            await disposalStarted.Task.WaitAsync(TestTimeout);
            Assert.False(first.Lease.Released.IsCompleted);
            Assert.False(second.Lease.Released.IsCompleted);
        }
        finally
        {
            allowDisposal.TrySetResult();
        }

        await disposal.WaitAsync(TestTimeout);
        Assert.True(first.Lease.Released.IsCompletedSuccessfully);
        Assert.True(second.Lease.Released.IsCompletedSuccessfully);
    }

    // Проверяет, что DisposeAsync менеджера завершается после освобождения всех инстансов и аренд.
    [Fact]
    public async Task CompletesAfterAllServersAndLeasesAreReleased()
    {
        var releaseStarted = CreateSignal();
        var allowRelease = CreateSignal();
        var disposalCount = 0;
        var firstLeaseMock = new OpcUaServerConfigurationLeaseMock(CreateConfiguration(), () =>
        {
            releaseStarted.TrySetResult();
            allowRelease.Task.WaitAsync(TestTimeout).GetAwaiter().GetResult();
        });
        var secondLeaseMock = new OpcUaServerConfigurationLeaseMock(CreateConfiguration());
        OpcUaServerInstanceStub CreateServerStub() => new(() =>
        {
            Interlocked.Increment(ref disposalCount);
            return ValueTask.CompletedTask;
        });

        var schedulerStub = new SignalSchedulerStub((_, _, _) => Task.CompletedTask);
        var manager = await StartServersAsync(schedulerStub,
            (firstLeaseMock, CreateServerStub()), (secondLeaseMock, CreateServerStub()));

        var disposal = Task.Run(async () => await manager.DisposeAsync());
        try
        {
            await releaseStarted.Task.WaitAsync(TestTimeout);
            Assert.False(disposal.IsCompleted);
        }
        finally
        {
            allowRelease.TrySetResult();
        }

        await disposal.WaitAsync(TestTimeout);
        Assert.Equal(2, disposalCount);
        Assert.True(firstLeaseMock.Released.IsCompletedSuccessfully);
        Assert.True(secondLeaseMock.Released.IsCompletedSuccessfully);
    }

    private static async Task<OpcUaServerManager> StartServersAsync(
        ISignalScheduler scheduler, params (IOpcUaServerConfigurationLease Lease, IOpcUaServerInstance Server)[] servers)
    {
        var byId = servers.ToDictionary(server => server.Lease.Configuration.Id);
        var manager = CreateManager(
            new OpcUaServerCatalogStub(id => byId[id].Lease),
            new OpcUaServerFactoryStub((configuration, _) =>
                Task.FromResult(new OpcUaServerStartResult(byId[configuration.Id].Server, [Guid.NewGuid()]))),
            scheduler);
        foreach (var serverId in byId.Keys)
            await manager.StartAsync(serverId, default).WaitAsync(TestTimeout);

        return manager;
    }
}
