using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.SignalCatalogTests;

/// <summary>
/// Каталог сохраняет определения сигналов и публикует снимки изменений форм существующих сигналов.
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
}
