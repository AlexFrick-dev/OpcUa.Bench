using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Storage;

public sealed partial class SqliteConfigurationStore : IConfigurationStore
{
    public partial SqliteConfigurationStore(string databasePath);
    public partial void Initialize();

    public partial Task<IReadOnlyList<SignalDefinition>> LoadSignalsAsync(CancellationToken cancellationToken);
    public partial Task SaveSignalAsync(SignalDefinition signal, CancellationToken cancellationToken);
    public partial Task SaveSignalsAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken);
    public partial Task DeleteSignalAsync(Guid signalId, CancellationToken cancellationToken);

    public partial Task<IReadOnlyList<OpcUaServerConfiguration>> LoadServersAsync(CancellationToken cancellationToken);
    public partial Task SaveServerAsync(OpcUaServerConfiguration server, CancellationToken cancellationToken);
    public partial Task DeleteServerAsync(Guid serverId, CancellationToken cancellationToken);
}
