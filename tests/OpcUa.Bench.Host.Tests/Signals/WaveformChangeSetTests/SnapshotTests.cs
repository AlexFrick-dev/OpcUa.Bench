using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Signals.WaveformChangeSetTests;

/// <summary>
/// Снимок возвращает формы этого сохранения по запрошенным идентификаторам.
/// SignalIds перечисляет идентификаторы всех форм снимка.
/// Замена формы во входном списке не меняет форму в снимке.
/// </summary>
public class SnapshotTests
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

    [Fact]
    public void SignalIdsListsAllFormsInSnapshot()
    {
        var first = CreateWaveform(45);
        var second = CreateWaveform(50);
        var third = CreateWaveform(55);
        var changeSet = new WaveformChangeSet([first, second, third]);

        var signalIds = changeSet.SignalIds;

        Assert.Equal(3, signalIds.Count);
        Assert.Contains(first.SignalId, signalIds);
        Assert.Contains(second.SignalId, signalIds);
        Assert.Contains(third.SignalId, signalIds);
    }

    [Fact]
    public void ReplacingFormInInputListPreservesSnapshot()
    {
        var first = CreateWaveform(45);
        var second = CreateWaveform(50);
        var third = CreateWaveform(55);
        var input = new List<SignalWaveform> { first, second, third };
        var changeSet = new WaveformChangeSet(input);

        input[1] = second with { SubmitInterval = TimeSpan.FromMilliseconds(100) };

        var waveform = Assert.Single(changeSet.GetWaveforms([second.SignalId]));
        Assert.Equal(second.SubmitInterval, waveform.SubmitInterval);
    }

    private static SignalWaveform CreateWaveform(int submitIntervalMilliseconds)
    {
        var step = TimeSpan.FromMilliseconds(10);
        return new SignalWaveform(Guid.NewGuid(), new SignalGrid(step, step),
            new ConstantSourceDefinition(1), TimeSpan.FromMilliseconds(submitIntervalMilliseconds));
    }
}
