using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Один запущенный сервер с нодами. После отключения от публикаций DisposeAsync освобождает его ресурсы.</summary>
public interface IOpcUaServerInstance : ISampleBatchSink, IAsyncDisposable;
