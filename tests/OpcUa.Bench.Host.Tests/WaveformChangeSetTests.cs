using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

/// <summary>
/// Снимок возвращает формы этого сохранения по запрошенным идентификаторам.
/// </summary>
public class WaveformChangeSetTests
{
    [Fact]
    public void GetWaveformsReturnsOnlyRequestedForms()
    {
        var first = CreateWaveform(45);
        var second = CreateWaveform(50);
        var third = CreateWaveform(55);
        var changeSet = new WaveformChangeSet([first, second, third]);

        var waveforms = changeSet.GetWaveforms([second.SignalId, third.SignalId]);

        Assert.Equal(2, waveforms.Count);
        Assert.Contains(second, waveforms);
        Assert.Contains(third, waveforms);
    }

    private static SignalWaveform CreateWaveform(int submitIntervalMilliseconds)
    {
        var step = TimeSpan.FromMilliseconds(10);
        return new SignalWaveform(Guid.NewGuid(), new SignalGrid(step, step),
            new ConstantSourceDefinition(1), TimeSpan.FromMilliseconds(submitIntervalMilliseconds));
    }
}
