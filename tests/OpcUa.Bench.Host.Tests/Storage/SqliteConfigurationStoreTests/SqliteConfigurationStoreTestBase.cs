using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.Storage.SqliteConfigurationStoreTests;

public abstract class SqliteConfigurationStoreTestBase : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("OpcUa.Bench-");
    protected readonly SqliteConfigurationStore store;

    protected SqliteConfigurationStoreTestBase() => store = OpenStore();

    protected SqliteConfigurationStore OpenStore()
    {
        var result = new SqliteConfigurationStore(Path.Combine(directory.FullName, "Data", "bench.db"));
        result.Initialize();
        return result;
    }

    public void Dispose() => directory.Delete(recursive: true);

    protected static SignalDefinition Signal(string name, SignalSourceDefinition? source = null, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), SignalName.Parse(name),
            new SignalGrid(TimeSpan.FromTicks(30), TimeSpan.FromTicks(3)),
            TimeSpan.FromTicks(7), source ?? new ConstantSourceDefinition(4.5));

    protected static OpcUaServerConfiguration Server(int port, params Guid[] ids) =>
        new(Guid.NewGuid(), port, 2000, 2048, new SignalSelection(ids, ["Цех.Насосы"]));
}
