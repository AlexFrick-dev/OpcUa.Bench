namespace OpcUa.Bench.Host.OpcUa;

/// <summary>
/// Токен HTTP-запроса ограничивает ожидание вызывающего кода. Принятая операция
/// продолжается до завершения независимо от отключения клиента.
/// </summary>
public interface IOpcUaServerManager
{
    /// <summary>Starts the server using a leased configuration snapshot and the selected signals.</summary>
    /// <returns>The server status at successful completion.</returns>
    Task<OpcUaServerStatus> StartAsync(Guid serverId, CancellationToken cancellationToken);

    /// <summary>Disconnects the server from publications before releasing its resources.</summary>
    /// <returns>The server status at successful completion.</returns>
    Task<OpcUaServerStatus> StopAsync(Guid serverId, CancellationToken cancellationToken);

    /// <summary>Stops and starts the server to apply the saved configuration.</summary>
    /// <returns>The server status at successful completion.</returns>
    Task<OpcUaServerStatus> RestartAsync(Guid serverId, CancellationToken cancellationToken);

    /// <summary>Снимок фактического состояния экземпляров, включая ошибки запуска.</summary>
    IReadOnlyList<OpcUaServerStatus> GetStatuses();
}
