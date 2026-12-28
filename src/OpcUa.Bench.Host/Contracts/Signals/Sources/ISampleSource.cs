namespace OpcUa.Bench.Host.Signals.Sources;

public interface ISampleSource
{
    /// <summary>Индекс отсчёта от начала воспроизведения, начиная с нуля.</summary>
    SignalValue GetValue(long sampleIndex);
}
