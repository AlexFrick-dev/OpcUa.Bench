using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;
using OpcUa.Bench.Host.Storage;

namespace OpcUa.Bench.Host.Tests.Signals.SignalCatalogTests;

/// <summary>
/// Каталог применяет критерии отбора к текущим определениям сигналов и возвращает снимок состава публикации.
/// </summary>
public class ResolveTests
{
    private static SignalDefinition Signal(string name, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), SignalName.Parse(name),
            new SignalGrid(TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(100)),
            TimeSpan.FromMilliseconds(50), new ConstantSourceDefinition(1));

    [Fact]
    public async Task OverlappingSelectionsIncludeGroupOnceAndRespectFolderBoundaries()
    {
        var group = Signal("Цех.Насосы.Давление[12]");
        var current = Signal("Цех.Ток");
        var catalog = new SignalCatalog(new TestStore([group, current, Signal("Цех2.Ток"), Signal("Цех")]));
        var selection = new SignalSelection([group.Id], ["цех", "Цех.Насосы"]);

        var snapshot = await catalog.ResolveAsync(selection, CancellationToken.None);

        Assert.Equal([group, current], snapshot);
        Assert.Equal(13, snapshot.Sum(signal => signal.Name.TagCount));
    }

    [Fact]
    public async Task MovingSignalsChangesFolderMembershipOnlyForNextSnapshot()
    {
        var direct = Signal("Цех.Ток");
        var byFolder = Signal("Цех.Давление");
        var store = new TestStore([direct, byFolder]);
        var catalog = new SignalCatalog(store);
        var ids = new List<Guid> { direct.Id };
        var paths = new List<string> { "Цех" };
        var selection = new SignalSelection(ids, paths);
        ids.Clear();
        paths.Clear();

        var first = await catalog.ResolveAsync(selection, CancellationToken.None);
        var moved = Signal("Резерв.Ток", direct.Id);
        var added = Signal("Цех.Температура");
        store.Signals.Clear();
        store.Signals.AddRange([moved, Signal("Резерв.Давление", byFolder.Id), added]);
        var second = await catalog.ResolveAsync(selection, CancellationToken.None);

        Assert.Equal([direct, byFolder], first);
        Assert.Equal([moved, added], second);
    }

    private sealed class TestStore(List<SignalDefinition> signals) : IConfigurationStore
    {
        public List<SignalDefinition> Signals { get; } = signals;

        public Task<IReadOnlyList<SignalDefinition>> LoadSignalsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignalDefinition>>(Signals);

        public Task SaveSignalAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveSignalsAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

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
