namespace OpcUa.Bench.Host.OpcUa;

public interface IOpcUaServerManager
{
    /// <summary>
    /// Разрешает выбор через каталог при запуске. Конфигурация и определения сигналов
    /// этого экземпляра остаются неизменными до остановки.
    /// </summary>
    Task StartAsync(OpcUaServerConfiguration configuration, CancellationToken cancellationToken);

    /// <summary>Сначала снимает регистрацию в планировщике, затем освобождает сервер.</summary>
    Task StopAsync(Guid serverId, CancellationToken cancellationToken);

    /// <summary>Снимок фактического состояния экземпляров, включая ошибки запуска.</summary>
    IReadOnlyList<OpcUaServerStatus> GetStatuses();
}
