using Microsoft.Data.Sqlite;
using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.Signals.SignalCatalogTests;

/// <summary>
/// Каталог сохраняет определения сигналов и публикует снимки изменений форм существующих сигналов.
/// Ошибка обработчика снимка не меняет результат уже выполненного сохранения.
/// </summary>
public class SaveTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");
    private readonly SqliteConfigurationStore store;
    private readonly SignalCatalog catalog;

    public SaveTests()
    {
        store = new SqliteConfigurationStore(Path.Combine(directory.FullName, "bench.db"));
        store.Initialize();
        catalog = new SignalCatalog(store);
    }

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task SavingOneChangedSignalPublishesItsWaveform()
    {
        var original = Signal("Ток");
        await store.SaveSignalAsync(original, default);
        var changed = Signal("Ток", id: original.Id, value: 2);
        var events = Observe(catalog);

        await catalog.SaveAsync(changed, default);

        var snapshot = Assert.Single(events);
        Assert.Equal(changed.Id, Assert.Single(snapshot.SignalIds));
        AssertWaveform(changed, Assert.Single(snapshot.GetWaveforms([changed.Id])));
    }

    [Fact]
    public async Task SavingBatchPublishesOneSnapshotWithAllChangedWaveforms()
    {
        SignalDefinition[] originals = [Signal("Ток"), Signal("Давление"), Signal("Температура")];
        foreach (var original in originals)
            await store.SaveSignalAsync(original, default);

        var changes = originals.Select((signal, index) =>
            Signal(signal.Name.FullName, id: signal.Id, value: index + 2)).ToArray();
        var events = Observe(catalog);

        await catalog.SaveAsync(changes, default);

        var snapshot = Assert.Single(events);
        Assert.Equal(changes.Length, snapshot.SignalIds.Count);
        foreach (var change in changes)
        {
            Assert.Contains(change.Id, snapshot.SignalIds);
            AssertWaveform(change, Assert.Single(snapshot.GetWaveforms([change.Id])));
        }
    }

    [Fact]
    public async Task GetAllReturnsSettingsFromSingleSave()
    {
        var original = Signal("Ток");
        await store.SaveSignalAsync(original, default);
        var changed = Signal("Ток", id: original.Id, value: 2, submitMilliseconds: 70);

        await catalog.SaveAsync(changed, default);

        Assert.Equal(changed, Assert.Single(await catalog.GetAllAsync(default)));
    }

    [Fact]
    public async Task GetAllReturnsEverySignalSavedInBatch()
    {
        var first = Signal("Давление");
        var second = Signal("Температура");
        await store.SaveSignalAsync(first, default);
        await store.SaveSignalAsync(second, default);
        SignalDefinition[] changes =
        [
            Signal("Давление", id: first.Id, value: 2, submitMilliseconds: 60),
            Signal("Температура", id: second.Id, value: 3, submitMilliseconds: 70)
        ];

        await catalog.SaveAsync(changes, default);

        var saved = await catalog.GetAllAsync(default);
        Assert.Equal(changes.Length, saved.Count);
        foreach (var change in changes)
            Assert.Contains(change, saved);
    }

    [Fact]
    public async Task WaveformsChangedWaitsForWriteAndCanReadSavedSettings()
    {
        var original = Signal("Ток");
        var changed = Signal("Ток", id: original.Id, value: 2);
        var storeFake = new ConfigurationStoreFake(original);
        var delayedCatalog = new SignalCatalog(storeFake);
        var events = Observe(delayedCatalog);
        Task<IReadOnlyList<SignalDefinition>>? readDuringEvent = null;
        delayedCatalog.WaveformsChanged += _ => readDuringEvent = delayedCatalog.GetAllAsync(default);
        var save = delayedCatalog.SaveAsync([changed], default);

        await storeFake.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.Empty(events);
        }
        finally
        {
            storeFake.ReleaseWrite.SetResult();
            await save;
        }

        Assert.Single(events);
        Assert.NotNull(readDuringEvent);
        Assert.Equal(changed, Assert.Single(await readDuringEvent));
    }

    [Fact]
    public async Task SaveSucceedsWhenWaveformsChangedHandlerThrows()
    {
        var original = Signal("Ток");
        await store.SaveSignalAsync(original, default);
        var changed = Signal("Ток", id: original.Id, value: 2);
        bool handlerCalled = false;
        catalog.WaveformsChanged += _ =>
        {
            handlerCalled = true;
            throw new InvalidOperationException("Планировщик не принял снимок.");
        };

        await catalog.SaveAsync(changed, default);

        Assert.True(handlerCalled);
        Assert.Equal(changed, Assert.Single(await catalog.GetAllAsync(default)));
    }

    [Fact]
    public async Task FailedBatchDoesNotPublishChangesOrPersistEarlierWrites()
    {
        var first = Signal("Давление");
        var second = Signal("Температура");
        await store.SaveSignalAsync(first, default);
        await store.SaveSignalAsync(second, default);
        SignalDefinition[] changes =
        [
            Signal("Давление", id: first.Id, value: 2),
            Signal("Давление", id: second.Id, value: 3)
        ];
        var events = Observe(catalog);

        await Assert.ThrowsAsync<SqliteException>(() => catalog.SaveAsync(changes, default));

        Assert.Empty(events);
        Assert.Equal(new[] { first, second }, await catalog.GetAllAsync(default));
    }

    [Fact]
    public async Task CancellationBeforeWriteKeepsPreviousSettingsAndPublishesNothing()
    {
        var original = Signal("Ток");
        var changed = Signal("Ток", id: original.Id, value: 2);
        var storeFake = new ConfigurationStoreFake(original);
        var delayedCatalog = new SignalCatalog(storeFake);
        var events = Observe(delayedCatalog);
        using var cancellation = new CancellationTokenSource();
        var save = delayedCatalog.SaveAsync([changed], cancellation.Token);

        await storeFake.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        Assert.Empty(events);
        Assert.Equal(original, Assert.Single(await delayedCatalog.GetAllAsync(default)));
    }

    [Fact]
    public async Task ChangingExistingDataTypeRejectsTheWholeBatch()
    {
        var first = Signal("Давление");
        var second = Signal("Температура");
        await store.SaveSignalAsync(first, default);
        await store.SaveSignalAsync(second, default);
        var changedType = new SignalDefinition(second.Id, second.Name, second.Grid, second.SubmitInterval,
            new ManualSourceDefinition(second.Grid.Period, [SignalValue.From(true)]));
        SignalDefinition[] changes = [Signal("Давление", id: first.Id, value: 2), changedType];
        var events = Observe(catalog);

        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.SaveAsync(changes, default));

        Assert.Empty(events);
        Assert.Equal(new[] { first, second }, await catalog.GetAllAsync(default));
    }

    [Fact]
    public async Task ConsecutiveSavesPublishTheirOwnSnapshotsInOrder()
    {
        var original = Signal("Ток");
        await store.SaveSignalAsync(original, default);
        var first = Signal("Ток", id: original.Id, value: 2);
        var second = Signal("Ток", id: original.Id, value: 3);
        var events = Observe(catalog);

        await catalog.SaveAsync([first], default);
        await catalog.SaveAsync([second], default);

        Assert.Collection(events,
            change => AssertWaveform(first, Assert.Single(change.GetWaveforms([original.Id]))),
            change => AssertWaveform(second, Assert.Single(change.GetWaveforms([original.Id]))));
    }

    [Fact]
    public async Task RenamingSignalPersistsNameWithoutPublishingChanges()
    {
        var original = Signal("Ток");
        await store.SaveSignalAsync(original, default);
        var renamed = Signal("ТокНасоса", id: original.Id);
        var events = Observe(catalog);

        await catalog.SaveAsync(renamed, default);

        Assert.Empty(events);
        Assert.Equal(renamed, Assert.Single(await catalog.GetAllAsync(default)));
    }

    [Fact]
    public async Task SavingUnchangedManualSignalDoesNotPublishChanges()
    {
        var original = Signal("Ток");
        var manual = new SignalDefinition(original.Id, original.Name, original.Grid, original.SubmitInterval,
            new ManualSourceDefinition(original.Grid.Period, [SignalValue.From(1d)]));
        await store.SaveSignalAsync(manual, default);
        var events = Observe(catalog);

        await catalog.SaveAsync(manual, default);

        Assert.Empty(events);
    }

    [Fact]
    public async Task CreatingSignalPersistsSettingsWithoutPublishingChanges()
    {
        var created = Signal("Ток");
        var events = Observe(catalog);

        await catalog.SaveAsync(created, default);

        Assert.Empty(events);
        Assert.Equal(created, Assert.Single(await catalog.GetAllAsync(default)));
    }

    private static SignalDefinition Signal(string name, Guid? id = null, double value = 1,
        int submitMilliseconds = 50) =>
        new(id ?? Guid.NewGuid(), SignalName.Parse(name),
            new SignalGrid(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(10)),
            TimeSpan.FromMilliseconds(submitMilliseconds), new ConstantSourceDefinition(value));

    private static List<IWaveformChangeSet> Observe(ISignalCatalog catalog)
    {
        var events = new List<IWaveformChangeSet>();
        catalog.WaveformsChanged += events.Add;
        return events;
    }

    private static void AssertWaveform(SignalDefinition expected, SignalWaveform actual) =>
        Assert.Equal(new SignalWaveform(expected.Id, expected.Grid, expected.Source, expected.SubmitInterval), actual);

    private sealed class ConfigurationStoreFake(SignalDefinition signal) : IConfigurationStore
    {
        private SignalDefinition saved = signal;

        public TaskCompletionSource WriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseWrite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<SignalDefinition>> LoadSignalsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalDefinition>>([saved]);

        public Task SaveSignalAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
            SaveSignalsAsync([signal], cancellationToken);

        public async Task SaveSignalsAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken)
        {
            WriteStarted.SetResult();
            await ReleaseWrite.Task.WaitAsync(cancellationToken);
            saved = Assert.Single(signals);
        }

        public Task DeleteSignalAsync(Guid signalId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<OpcUaServerConfiguration>> LoadServersAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveServerAsync(OpcUaServerConfiguration server, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteServerAsync(Guid serverId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
