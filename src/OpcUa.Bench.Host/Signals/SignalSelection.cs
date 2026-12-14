using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals;

public sealed record SignalSelection
{
    public ImmutableHashSet<Guid> SignalIds { get; }
    public ImmutableHashSet<string> FolderPaths { get; }

    public SignalSelection(IEnumerable<Guid> signalIds, IEnumerable<string> folderPaths)
    {
        SignalIds = signalIds.ToImmutableHashSet();
        FolderPaths = folderPaths.ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public bool Includes(SignalDefinition signal)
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
