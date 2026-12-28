using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalSelection
{
    public partial ImmutableHashSet<Guid> SignalIds { get; }
    public partial ImmutableHashSet<string> FolderPaths { get; }

    public partial SignalSelection(IEnumerable<Guid> signalIds, IEnumerable<string> folderPaths);
    public partial bool Includes(SignalDefinition signal);
}
