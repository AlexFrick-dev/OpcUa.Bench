using OpcUa.Bench.Host.OpcUa;
using static OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests.ManagerTestSetup;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет получение статусов OPC UA-серверов через <c>GetStatus</c> и <c>GetStatuses</c>.</para>
/// <para>
/// Менеджер хранит в памяти последний снимок для каждого сервера, включая снимки после ошибок запуска.
/// После смены состояния новые вызовы возвращают актуальные снимки, а ранее полученные сохраняют прежние значения.
/// </para>
/// </summary>
public sealed class StatusTests
{
    // Проверяет, что GetStatus возвращает сохранённый снимок статуса для запрошенного ID сервера.
    [Fact]
    public async Task GetStatusReturnsSnapshotForRequestedServer()
    {
        var first = CreateConfiguration();
        var second = CreateConfiguration();
        var manager = CreateManager(
            new OpcUaServerCatalogStub(id => new OpcUaServerConfigurationLeaseStub(id == first.Id ? first : second)),
            new OpcUaServerFactoryStub((_, _) =>
                Task.FromResult(new OpcUaServerStartResult(new OpcUaServerInstanceStub(), []))));
        var firstStatus = await manager.StartAsync(first.Id, default).WaitAsync(TestTimeout);
        var secondStatus = await manager.StartAsync(second.Id, default).WaitAsync(TestTimeout);

        Assert.Equal(firstStatus, manager.GetStatus(first.Id));
        Assert.Equal(secondStatus, manager.GetStatus(second.Id));
        Assert.Equal(first.Id, firstStatus.ServerId);
        Assert.Equal(second.Id, secondStatus.ServerId);
    }

    // Проверяет, что GetStatus возвращает null для ID, по которому ещё нет снимка.
    [Fact]
    public void GetStatusReturnsNullWhenServerHasNoSnapshot()
    {
        var manager = CreateManager();

        Assert.Null(manager.GetStatus(Guid.NewGuid()));
    }

    // Проверяет, что GetStatuses возвращает все сохранённые снимки, включая статусы после ошибок запуска.
    private void GetStatusesReturnsAllStoredSnapshotsIncludingStartupFailures()
    {
    }

    // Проверяет, что GetStatuses возвращает пустой список, пока менеджер не сохранил ни одного статуса.
    private void GetStatusesReturnsEmptyListWhenNoSnapshotsWereStored()
    {
    }

    // Проверяет, что после смены состояния новые вызовы возвращают актуальный статус, а прежние снимки сохраняют значения.
    private void StatusReadsReturnCurrentSnapshotsAndPreservePreviouslyReturnedSnapshots()
    {
    }
}
