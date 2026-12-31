namespace OpcUa.Bench.Host.OpcUa;

/// <summary>Результат успешного запуска OPC UA-сервера.</summary>
/// <param name="Server">Запущенный сервер с нодами, готовыми принимать отсчёты.</param>
/// <param name="SignalIds">Снимок идентификаторов сигналов, для которых созданы ноды, без повторов.</param>
public sealed record OpcUaServerStartResult(IOpcUaServerInstance Server, IReadOnlyList<Guid> SignalIds);
