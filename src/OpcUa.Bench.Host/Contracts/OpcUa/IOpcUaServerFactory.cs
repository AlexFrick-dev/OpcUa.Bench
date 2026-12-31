namespace OpcUa.Bench.Host.OpcUa;

public interface IOpcUaServerFactory
{
    /// <summary>Разрешает выборку сигналов из снимка конфигурации, создаёт ноды и запускает сервер.</summary>
    /// <remarks>При ошибке запуска фабрика сама освобождает частично созданный сервер.</remarks>
    Task<OpcUaServerStartResult> StartAsync(
        OpcUaServerConfiguration configuration, CancellationToken cancellationToken);
}
