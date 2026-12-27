using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Signals.Sources.ManualSourceDefinitionTests;

public class ValidationTests
{
    [Fact]
    public void ManualPointsMustHaveTheSameType()
    {
        var step = TimeSpan.FromSeconds(1);
        Assert.Throws<ArgumentException>(() => new ManualSourceDefinition(step, []));
        Assert.Throws<ArgumentException>(() =>
            new ManualSourceDefinition(step, [SignalValue.From(1), SignalValue.From(true)]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RejectsNonPositivePointStep(int ticks) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ManualSourceDefinition(TimeSpan.FromTicks(ticks), [SignalValue.From(1)]));

    [Fact]
    public void RejectsUnsupportedInterpolation()
    {
        var step = TimeSpan.FromSeconds(1);
        Assert.Throws<ArgumentException>(() =>
            new ManualSourceDefinition(step, [SignalValue.From(1)], InterpolationMode.Linear));
        Assert.Throws<ArgumentException>(() =>
            new ManualSourceDefinition(step, [SignalValue.From(true)], InterpolationMode.Linear));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ManualSourceDefinition(step, [SignalValue.From(1d)], (InterpolationMode)42));
    }
}
