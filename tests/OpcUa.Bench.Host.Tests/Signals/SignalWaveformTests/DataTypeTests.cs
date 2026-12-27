using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Signals.SignalWaveformTests;

/// <summary>
/// Тип данных формы сигнала совпадает с типом данных её источника.
/// </summary>
public class DataTypeTests
{
    [Fact]
    public void DataTypeMatchesSourceDefinition()
    {
        var step = TimeSpan.FromMilliseconds(10);
        var source = new ManualSourceDefinition(step, [SignalValue.From(true)]);
        var waveform = new SignalWaveform(Guid.NewGuid(), new SignalGrid(step, step), source, step);

        Assert.Equal(source.DataType, waveform.DataType);
    }
}
