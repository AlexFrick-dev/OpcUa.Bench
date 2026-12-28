using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalSelection
{
    private readonly ImmutableHashSet<Guid> signalIds;
    private readonly ImmutableHashSet<string> folderPaths;

    public partial ImmutableHashSet<Guid> SignalIds { get => signalIds; }
    public partial ImmutableHashSet<string> FolderPaths { get => folderPaths; }

    public partial SignalSelection(IEnumerable<Guid> signalIds, IEnumerable<string> folderPaths)
    {
        this.signalIds = signalIds.ToImmutableHashSet();
        this.folderPaths = folderPaths.ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public partial bool Includes(SignalDefinition signal)
    {
        if (SignalIds.Contains(signal.Id))
            return true;

        string folder = signal.Name.Folder;
        while (folder.Length > 0)
        {
            if (FolderPaths.Contains(folder))
                return true;

            int separator = folder.LastIndexOf('.');
            if (separator < 0)
                break;

            folder = folder[..separator];
        }

        return false;
    }
}
