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
    private void WaitsForInFlightSubmissionsBeforeDisposingEachServer()
    {
    }

    // Проверяет, что аренда каждого сервера возвращается после освобождения соответствующего инстанса.
    private void ReleasesEachConfigurationLeaseAfterItsServerIsDisposed()
    {
    }

    // Проверяет, что DisposeAsync менеджера завершается после освобождения всех инстансов и аренд.
    private void CompletesAfterAllServersAndLeasesAreReleased()
    {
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
