using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.OpcUa;

public interface IOpcUaServerFactory
{
    /// <summary>При ошибке запуска фабрика сама освобождает частично созданный сервер.</summary>
    Task<IOpcUaServerInstance> StartAsync(OpcUaServerConfiguration configuration,
        IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken);
}
