using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.Signals.SignalCatalogTests;

/// <summary>
/// Каталог возвращает сохранённые настройки форм сигналов по запрошенным идентификаторам.
/// </summary>
public sealed class ReadWaveformsTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task GetWaveformsReturnsSavedSettingsForRequestedIds()
    {
        var store = new SqliteConfigurationStore(Path.Combine(directory.FullName, "bench.db"));
        store.Initialize();
        ISignalCatalog catalog = new SignalCatalog(store);
        var a = new SignalWaveform(Guid.NewGuid(), new SignalGrid(TimeSpan.FromMilliseconds(100),
            TimeSpan.FromMilliseconds(10)), new ConstantSourceDefinition(4), TimeSpan.FromMilliseconds(50));
        var b = new SignalWaveform(Guid.NewGuid(), new SignalGrid(TimeSpan.FromMilliseconds(120),
            TimeSpan.FromMilliseconds(20)), new SineSourceDefinition(2, 5), TimeSpan.FromMilliseconds(60));
        var c = new SignalWaveform(Guid.NewGuid(), new SignalGrid(TimeSpan.FromMilliseconds(150),
            TimeSpan.FromMilliseconds(30)), new SawSourceDefinition(3, 7), TimeSpan.FromMilliseconds(90));
        await store.SaveSignalsAsync([Definition("A", a), Definition("B", b), Definition("C", c)], default);

        var result = await catalog.GetWaveformsAsync([b.SignalId, c.SignalId], default);

        Assert.Equal(2, result.Count);
        Assert.Contains(b, result);
        Assert.Contains(c, result);
    }

    private static SignalDefinition Definition(string name, SignalWaveform waveform) =>
        new(waveform.SignalId, SignalName.Parse(name), waveform.Grid, waveform.SubmitInterval, waveform.Source);
}
