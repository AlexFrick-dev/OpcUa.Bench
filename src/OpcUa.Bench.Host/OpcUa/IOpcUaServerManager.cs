namespace OpcUa.Bench.Host.OpcUa;

/// <summary>
/// Токен HTTP-запроса ограничивает ожидание вызывающего кода. Принятая операция
/// продолжается до завершения независимо от отключения клиента.
/// </summary>
public interface IOpcUaServerManager
{
    /// <summary>
    /// Разрешает выбор через каталог при запуске. Конфигурация и определения сигналов
    /// этого экземпляра остаются неизменными до остановки.
    /// </summary>
    Task StartAsync(OpcUaServerConfiguration configuration, CancellationToken cancellationToken);

    /// <summary>Сначала отключает сервер от публикаций, затем освобождает его ресурсы.</summary>
    Task StopAsync(Guid serverId, CancellationToken cancellationToken);

    /// <summary>Под той же блокировкой останавливает экземпляр и удаляет конфигурацию.</summary>
    Task DeleteAsync(Guid serverId, CancellationToken cancellationToken);

    /// <summary>Снимок фактического состояния экземпляров, включая ошибки запуска.</summary>
    IReadOnlyList<OpcUaServerStatus> GetStatuses();
}
