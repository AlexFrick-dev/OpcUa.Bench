using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Один запущенный сервер с нодами. После отключения от публикаций DisposeAsync освобождает его ресурсы.</summary>
public interface IOpcUaServerInstance : ISampleBatchSink, IAsyncDisposable;

public interface IOpcUaServerFactory
{
    /// <summary>При ошибке запуска фабрика сама освобождает частично созданный сервер.</summary>
    Task<IOpcUaServerInstance> StartAsync(OpcUaServerConfiguration configuration,
        IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken);
}
