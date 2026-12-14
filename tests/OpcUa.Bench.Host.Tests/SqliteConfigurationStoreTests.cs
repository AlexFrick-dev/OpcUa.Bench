using Microsoft.Data.Sqlite;
using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests;

public sealed class SqliteConfigurationStoreTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");
    private readonly SqliteConfigurationStore store;

    public SqliteConfigurationStoreTests() => store = OpenStore();

    private SqliteConfigurationStore OpenStore()
    {
        var result = new SqliteConfigurationStore(Path.Combine(directory.FullName, "Data", "bench.db"));
        result.Initialize();
        return result;
    }

    public void Dispose() => directory.Delete(recursive: true);

    private static SignalDefinition Signal(string name, SignalSourceDefinition? source = null, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), SignalName.Parse(name),
            new SignalGrid(TimeSpan.FromTicks(30), TimeSpan.FromTicks(3)),
            TimeSpan.FromTicks(7), source ?? new ConstantSourceDefinition(4.5));

    private static OpcUaServerConfiguration Server(int port, params Guid[] ids) =>
        new(Guid.NewGuid(), port, 2000, 2048, new SignalSelection(ids, ["Цех.Насосы"]));

    [Fact]
    public async Task ReopeningPreservesEverySourceAndIndependentTimeSteps()
    {
        var step = TimeSpan.FromTicks(15);
        SignalDefinition[] signals =
        [
            Signal("Цех.Давление[12]"),
            Signal("Цех.Синус", new SineSourceDefinition(3.2, -1.5, 6)),
            Signal("Цех.Пила", new SawSourceDefinition(7.5, 0.1, 3, Descending: true)),
            Signal("Цех.Уровень", new ManualSourceDefinition(step,
                [SignalValue.From(-2.25), SignalValue.From(Math.PI)], InterpolationMode.Linear)),
            Signal("Цех.Пуск", new ManualSourceDefinition(step, [SignalValue.From(true), SignalValue.From(false)])),
            Signal("Цех.Режим", new ManualSourceDefinition(step,
                [SignalValue.From(int.MinValue), SignalValue.From(int.MaxValue)]))
        ];
        foreach (var signal in signals)
            await store.SaveSignalAsync(signal, default);

        var loaded = (await OpenStore().LoadSignalsAsync(default)).ToDictionary(s => s.Id);
        Assert.Equal(signals.Length, loaded.Count);
        foreach (var signal in signals)
        {
            var actual = loaded[signal.Id];
            Assert.Equal(signal.Name, actual.Name);
            Assert.Equal(signal.Grid, actual.Grid);
            Assert.Equal(signal.SubmitInterval, actual.SubmitInterval);
            if (signal.Source is ManualSourceDefinition manual)
            {
                var source = Assert.IsType<ManualSourceDefinition>(actual.Source);
                Assert.Equal(manual.PointStep, source.PointStep);
                Assert.Equal(manual.Interpolation, source.Interpolation);
                Assert.Equal<SignalValue>(manual.Points, source.Points);
            }
            else
                Assert.Equal(signal.Source, actual.Source);
        }
    }

    [Fact]
    public async Task FullNamesAreUniqueIgnoringCaseIncludingCyrillic()
    {
        var signal = Signal("Цех.Давление[12]");
        await store.SaveSignalAsync(signal, default);
        var duplicate = Signal("цех.ДАВЛЕНИЕ[12]");
        var error = await Assert.ThrowsAsync<SqliteException>(() => store.SaveSignalAsync(duplicate, default));
        Assert.Equal(2067, error.SqliteExtendedErrorCode); // SQLITE_CONSTRAINT_UNIQUE

        var renamed = Signal("ЦЕХ.давление[12]", id: signal.Id);
        await store.SaveSignalAsync(renamed, default);
        Assert.Equal(renamed, Assert.Single(await store.LoadSignalsAsync(default)));
    }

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

    [Fact]
    public async Task RejectsDuplicateServerPort()
    {
        await store.SaveServerAsync(Server(4850), default);
        var error = await Assert.ThrowsAsync<SqliteException>(() => store.SaveServerAsync(Server(4850), default));
        Assert.Equal(2067, error.SqliteExtendedErrorCode);
        Assert.Single(await store.LoadServersAsync(default));
    }
}
