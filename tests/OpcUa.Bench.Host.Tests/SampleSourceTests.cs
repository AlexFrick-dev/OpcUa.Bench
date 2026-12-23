using System.Runtime.CompilerServices;
using OpcUa.Bench.Host.Scheduling;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

/// <summary>Фабрика создаёт источники отсчётов по типу источника, его параметрам и сетке сигнала.</summary>
public class SampleSourceTests
{
    private static ISampleSource Create(SignalSourceDefinition definition)
    {
        var signal = new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Тест"),
            new SignalGrid(TimeSpan.FromMilliseconds(8), TimeSpan.FromMilliseconds(1)),
            TimeSpan.FromMilliseconds(50), definition);

        return new SampleSourceFactory().Create(signal);
    }

    [Fact]
    public void BatchElementContainsNoManagedReferences() =>
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<SignalSample>());

    [Fact]
    public void ManualSourcePreservesBooleanAndDoubleSamples()
    {
        var discrete = Create(new ManualSourceDefinition(TimeSpan.FromMilliseconds(1),
            Enumerable.Range(0, 8).Select(i => SignalValue.From(i % 2 == 0))));
        var measurement = Create(new ManualSourceDefinition(TimeSpan.FromMilliseconds(1),
            Enumerable.Range(0, 8).Select(i => SignalValue.From(i / 2d))));

        Assert.True(discrete.GetValue(8).AsBoolean());
        Assert.False(discrete.GetValue(9).AsBoolean());
        Assert.Equal(0.5, measurement.GetValue(9).AsDouble());
    }

    [Fact]
    public void ManualSourceTakesSnapshotAndRepeatsWithLongIndices()
    {
        var samples = Enumerable.Range(0, 8).Select(SignalValue.From).ToArray();
        var source = Create(new ManualSourceDefinition(TimeSpan.FromMilliseconds(1), samples));
        samples[0] = SignalValue.From(99);
        Assert.Equal(0, source.GetValue(8).AsInt32());
        Assert.Equal(7, source.GetValue(long.MaxValue).AsInt32());
    }

    [Fact]
    public void SignalValuesRetainTypeAndPrecision()
    {
        Assert.Equal(int.MinValue, SignalValue.From(int.MinValue).AsInt32());
        Assert.Equal(int.MaxValue, SignalValue.From(int.MaxValue).AsInt32());
        Assert.True(SignalValue.From(true).AsBoolean());
        Assert.False(SignalValue.From(false).AsBoolean());
        Assert.Equal(Math.PI, SignalValue.From(Math.PI).AsDouble());
        Assert.Throws<InvalidOperationException>(() => SignalValue.From(1).AsBoolean());
        Assert.Throws<InvalidOperationException>(() => SignalValue.From(false).AsInt32());
        Assert.Throws<InvalidOperationException>(() => SignalValue.From(0).AsDouble());
    }

    [Fact]
    public void SineUsesAmplitudeOffsetAndCycles()
    {
        var source = Create(new SineSourceDefinition(2, 3, 2));
        double[] expected = [3, 5, 3, 1, 3, 5, 3, 1, 3];
        for (int i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], source.GetValue(i).AsDouble(), 12);
    }

    [Fact]
    public void CreateFromWaveformUsesSourceParametersAndGrid()
    {
        var grid = new SignalGrid(TimeSpan.FromMilliseconds(12), TimeSpan.FromMilliseconds(2));
        var waveform = new SignalWaveform(Guid.NewGuid(), grid, new SineSourceDefinition(2, 3),
            TimeSpan.FromMilliseconds(50));
        ISampleSourceFactory factory = new SampleSourceFactory();

        var source = factory.Create(waveform);

        Assert.Equal(3d, source.GetValue(0).AsDouble(), 12);
        Assert.Equal(3 + Math.Sqrt(3), source.GetValue(1).AsDouble(), 12);
        Assert.Equal(3 - Math.Sqrt(3), source.GetValue(4).AsDouble(), 12);
        Assert.Equal(3d, source.GetValue(6).AsDouble(), 12);
    }

    [Theory]
    [InlineData(false, 1, 4)]
    [InlineData(true, 5, 2)]
    public void SawRestartsAtCycleBoundary(bool descending, double start, double last)
    {
        var source = Create(new SawSourceDefinition(2, 3, 2, descending));
        Assert.Equal(start, source.GetValue(0).AsDouble());
        Assert.Equal(last, source.GetValue(3).AsDouble());
        Assert.Equal(start, source.GetValue(4).AsDouble());
        Assert.Equal(start, source.GetValue(8).AsDouble());
    }

    [Fact]
    public void ConstantAlwaysProducesDouble()
    {
        var source = Create(new ConstantSourceDefinition(42));
        Assert.Equal(42d, source.GetValue(long.MaxValue).AsDouble());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void RejectsInvalidCycles(int cycles) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SineSourceDefinition(1, 0, cycles));
}
