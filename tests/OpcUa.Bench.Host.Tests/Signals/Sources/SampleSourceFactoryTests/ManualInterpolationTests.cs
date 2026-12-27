using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Signals.Sources.SampleSourceFactoryTests;

public class ManualInterpolationTests
{
    private static ISampleSource Create(ManualSourceDefinition manual, TimeSpan period, TimeSpan sampleStep)
    {
        var signal = new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Тест"),
            new SignalGrid(period, sampleStep), TimeSpan.FromMilliseconds(50), manual);

        return new SampleSourceFactory().Create(signal);
    }

    [Fact]
    public void HourlyPointsSupportDifferentSampleRatesAndWrapAtMidnight()
    {
        var points = new double[24];
        points[0] = 100;
        points[1] = 160;
        points[23] = 110;
        var manual = new ManualSourceDefinition(TimeSpan.FromHours(1),
            points.Select(SignalValue.From), InterpolationMode.Linear);
        var seconds = Create(manual, TimeSpan.FromDays(1), TimeSpan.FromSeconds(1));
        var milliseconds = Create(manual, TimeSpan.FromDays(1), TimeSpan.FromMilliseconds(1));

        Assert.Equal(100d, seconds.GetValue(0).AsDouble());
        Assert.Equal(100 + 1d / 60, seconds.GetValue(1).AsDouble(), 10);
        Assert.Equal(130d, seconds.GetValue(1800).AsDouble());
        Assert.Equal(160d, seconds.GetValue(3600).AsDouble());
        Assert.Equal(105d, seconds.GetValue(84600).AsDouble());
        Assert.Equal(100d, seconds.GetValue(86400).AsDouble());
        Assert.Equal(105d, milliseconds.GetValue(84_600_000).AsDouble());
        Assert.Equal(24, manual.Points.Length);
    }

    [Theory]
    [InlineData(InterpolationMode.Linear, 3, 6, 6)]
    [InlineData(InterpolationMode.Previous, 0, 4, 8)]
    public void ThreeMillisecondSamplesCrossFourMillisecondPointIntervals(
        InterpolationMode mode, double at3, double at6, double at9)
    {
        var manual = new ManualSourceDefinition(TimeSpan.FromMilliseconds(4),
            [SignalValue.From(0d), SignalValue.From(4d), SignalValue.From(8d)], mode);
        var source = Create(manual, TimeSpan.FromMilliseconds(12), TimeSpan.FromMilliseconds(3));

        Assert.Equal(at3, source.GetValue(1).AsDouble());
        Assert.Equal(at6, source.GetValue(2).AsDouble());
        Assert.Equal(at9, source.GetValue(3).AsDouble());
        Assert.Equal(0d, source.GetValue(4).AsDouble());
        Assert.Equal(at9, source.GetValue(long.MaxValue).AsDouble());
    }

    [Fact]
    public void BooleanAndStateHoldUntilNextPoint()
    {
        var step = TimeSpan.FromSeconds(2);
        var period = TimeSpan.FromSeconds(4);
        var sampleStep = TimeSpan.FromSeconds(1);
        var flag = Create(new ManualSourceDefinition(step, [SignalValue.From(false), SignalValue.From(true)]),
            period, sampleStep);
        var state = Create(new ManualSourceDefinition(step, [SignalValue.From(1), SignalValue.From(5)]),
            period, sampleStep);

        Assert.False(flag.GetValue(1).AsBoolean());
        Assert.True(flag.GetValue(2).AsBoolean());
        Assert.True(flag.GetValue(3).AsBoolean());
        Assert.False(flag.GetValue(4).AsBoolean());
        Assert.Equal(1, state.GetValue(1).AsInt32());
        Assert.Equal(5, state.GetValue(2).AsInt32());
        Assert.Equal(5, state.GetValue(3).AsInt32());
        Assert.Equal(1, state.GetValue(4).AsInt32());
    }

    [Theory]
    [InlineData(InterpolationMode.Linear, 10)]
    [InlineData(InterpolationMode.Previous, 8)]
    public void CoarseSamplingUsesThePointsSurroundingTheRequestedTime(InterpolationMode mode, double expected)
    {
        var manual = new ManualSourceDefinition(TimeSpan.FromMilliseconds(2),
            [SignalValue.From(0d), SignalValue.From(8d), SignalValue.From(12d),
             SignalValue.From(20d), SignalValue.From(25d), SignalValue.From(30d)], mode);
        var source = Create(manual, TimeSpan.FromMilliseconds(12), TimeSpan.FromMilliseconds(3));

        Assert.Equal(expected, source.GetValue(1).AsDouble());
        Assert.Equal(20d, source.GetValue(2).AsDouble());
        Assert.Equal(0d, source.GetValue(4).AsDouble());
    }

    [Fact]
    public void LargeSampleIndexWrapsBeforeConvertingToTicks()
    {
        var manual = new ManualSourceDefinition(TimeSpan.FromHours(12),
            [SignalValue.From(0d), SignalValue.From(24d)], InterpolationMode.Linear);
        var period = TimeSpan.FromDays(1);
        var source = Create(manual, period, TimeSpan.FromTicks(10));
        long samplesPerDay = period.Ticks / 10;

        Assert.Equal(12d, source.GetValue(20_000_000 * samplesPerDay + samplesPerDay / 4).AsDouble());
    }

    [Fact]
    public void APeriodWithOnePointStaysConstant()
    {
        var period = TimeSpan.FromDays(1);
        var manual = new ManualSourceDefinition(period, [SignalValue.From(42d)], InterpolationMode.Linear);
        var source = Create(manual, period, TimeSpan.FromTicks(1));

        Assert.Equal(42d, source.GetValue(long.MaxValue).AsDouble());
    }
}
