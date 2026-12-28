namespace OpcUa.Bench.Host.Scheduling;

public interface ISampleBatchSink
{
    /// <summary>
    /// Передаёт непустую пачку всем нодам сигнала на этом сервере.
    /// Планировщик может переиспользовать буфер сразу после возврата.
    /// </summary>
    void Submit(Guid signalId, ReadOnlySpan<SignalSample> samples);
}
