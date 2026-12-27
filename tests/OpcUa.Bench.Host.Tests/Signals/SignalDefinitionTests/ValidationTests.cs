using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Signals.SignalDefinitionTests;

public class ValidationTests
{
    [Fact]
    public void SubmitIntervalIsIndependentOfGrid()
    {
        var grid = new SignalGrid(TimeSpan.FromMilliseconds(70), TimeSpan.FromMilliseconds(7));
        var signal = new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Ток"), grid,
            TimeSpan.FromMilliseconds(50), new ConstantSourceDefinition(1));

        Assert.Equal(10, signal.Grid.SampleCount);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SignalDefinition(signal.Id, signal.Name, grid, TimeSpan.Zero, signal.Source));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(long.MaxValue)]
    public void ManualPointsMustCoverExactlyOnePeriod(long pointStepTicks)
    {
        var grid = new SignalGrid(TimeSpan.FromTicks(10), TimeSpan.FromTicks(1));
        var manual = new ManualSourceDefinition(TimeSpan.FromTicks(pointStepTicks),
            [SignalValue.From(1), SignalValue.From(2)]);
        Assert.Throws<ArgumentException>(() =>
            new SignalDefinition(Guid.NewGuid(), SignalName.Parse("Режим"), grid, TimeSpan.FromSeconds(1), manual));
    }
}
