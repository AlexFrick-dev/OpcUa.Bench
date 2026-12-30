namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Принимает внутренние ошибки экземпляров OPC UA-серверов.</summary>
public interface IOpcUaServerFaultHandler
{
    Task HandleFaultAsync(ServerFault fault, CancellationToken cancellationToken);
}
