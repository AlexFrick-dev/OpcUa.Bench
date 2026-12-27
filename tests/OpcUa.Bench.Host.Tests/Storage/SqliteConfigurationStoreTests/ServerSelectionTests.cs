using Microsoft.Data.Sqlite;
using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Storage.SqliteConfigurationStoreTests;

public sealed class ServerSelectionTests : SqliteConfigurationStoreTestBase
{
    [Fact]
    public async Task MovingAndEditingSignalKeepsDirectSelectionAndReevaluatesFolders()
    {
        var signal = Signal("Цех.Насосы.Ток");
        await store.SaveSignalAsync(signal, default);
        var direct = Server(4850, signal.Id);
        var folder = Server(4851);
        await store.SaveServerAsync(direct, default);
        await store.SaveServerAsync(folder, default);
        var changed = new SignalDefinition(signal.Id, SignalName.Parse("Резерв.Ток"),
            new SignalGrid(TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(100)),
            TimeSpan.FromMilliseconds(50), new SineSourceDefinition(2, 1));
        await store.SaveSignalAsync(changed, default);

        var reopened = OpenStore();
        var catalog = new SignalCatalog(reopened);
        var servers = (await reopened.LoadServersAsync(default)).ToDictionary(s => s.Id);
        Assert.Equal(changed, Assert.Single(await catalog.ResolveAsync(servers[direct.Id].Selection, default)));
        Assert.Empty(await catalog.ResolveAsync(servers[folder.Id].Selection, default));
    }

    [Fact]
    public async Task DeletingSignalRemovesOnlyItsDirectReferencesAcrossServers()
    {
        var removed = Signal("Цех.Насосы.Давление");
        var kept = Signal("Цех.Ток");
        await store.SaveSignalAsync(removed, default);
        await store.SaveSignalAsync(kept, default);
        await store.SaveServerAsync(Server(4850, removed.Id, kept.Id), default);
        await store.SaveServerAsync(Server(4851, removed.Id), default);

        await store.DeleteSignalAsync(removed.Id, default);

        var reopened = OpenStore();
        Assert.Equal(kept, Assert.Single(await reopened.LoadSignalsAsync(default)));
        var servers = (await reopened.LoadServersAsync(default)).ToDictionary(s => s.Port);
        Assert.Equal(kept.Id, Assert.Single(servers[4850].Selection.SignalIds));
        Assert.Empty(servers[4851].Selection.SignalIds);
        Assert.All(servers.Values, s => Assert.True(s.Selection.FolderPaths.SetEquals(["цех.насосы"])));
    }

    [Fact]
    public async Task ServerUpdateReplacesSelectionAndDeletionKeepsSignals()
    {
        var first = Signal("Ток");
        var second = Signal("Давление");
        await store.SaveSignalAsync(first, default);
        await store.SaveSignalAsync(second, default);
        var server = Server(4850, first.Id);
        await store.SaveServerAsync(server, default);
        var changed = new OpcUaServerConfiguration(server.Id, 4852, uint.MaxValue, 4096,
            new SignalSelection([second.Id], ["Резерв", "Цех"]));
        await store.SaveServerAsync(changed, default);

        var actual = Assert.Single(await OpenStore().LoadServersAsync(default));
        Assert.Equal(changed.Id, actual.Id);
        Assert.Equal(changed.Port, actual.Port);
        Assert.Equal(changed.MaxNotificationsPerPublish, actual.MaxNotificationsPerPublish);
        Assert.Equal(changed.NotificationQueueSize, actual.NotificationQueueSize);
        Assert.Equal(second.Id, Assert.Single(actual.Selection.SignalIds));
        Assert.True(actual.Selection.FolderPaths.SetEquals(changed.Selection.FolderPaths));

        await store.DeleteServerAsync(server.Id, default);
        Assert.Empty(await store.LoadServersAsync(default));
        Assert.Equal(2, (await store.LoadSignalsAsync(default)).Count);
    }

    [Fact]
    public async Task MissingSignalRollsBackServerAndSelectionChanges()
    {
        var signal = Signal("Ток");
        await store.SaveSignalAsync(signal, default);
        var server = Server(4850, signal.Id);
        await store.SaveServerAsync(server, default);
        var invalid = server with { Port = 4851, Selection = new SignalSelection([Guid.NewGuid()], []) };

        var error = await Assert.ThrowsAsync<SqliteException>(() => store.SaveServerAsync(invalid, default));
        Assert.Equal(787, error.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_FOREIGNKEY
        var actual = Assert.Single(await OpenStore().LoadServersAsync(default));
        Assert.Equal(server.Port, actual.Port);
        Assert.Equal(signal.Id, Assert.Single(actual.Selection.SignalIds));
        Assert.True(actual.Selection.FolderPaths.SetEquals(server.Selection.FolderPaths));
    }
}
