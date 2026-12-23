using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Storage;

public interface IConfigurationStore
{
    Task<IReadOnlyList<SignalDefinition>> LoadSignalsAsync(CancellationToken cancellationToken);

    /// <summary>При записи обеспечивает уникальность полного имени без учёта регистра.</summary>
    Task SaveSignalAsync(SignalDefinition signal, CancellationToken cancellationToken);
    /// <summary>Сохраняет пакет определений сигналов атомарно.</summary>
    Task SaveSignalsAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken);

    /// <summary>В одной транзакции удаляет сигнал и прямые ссылки на него из конфигураций серверов.</summary>
    Task DeleteSignalAsync(Guid signalId, CancellationToken cancellationToken);

    Task<IReadOnlyList<OpcUaServerConfiguration>> LoadServersAsync(CancellationToken cancellationToken);

    Task SaveServerAsync(OpcUaServerConfiguration server, CancellationToken cancellationToken);

    Task DeleteServerAsync(Guid serverId, CancellationToken cancellationToken);
}
