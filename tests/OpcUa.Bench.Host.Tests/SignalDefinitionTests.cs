using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests;

public class SignalDefinitionTests
{
    [Theory]
    [InlineData("Ток", "", "Ток", 1)]
    [InlineData("Насосы.Цех.Давление[12]", "Насосы.Цех", "Давление", 12)]
    [InlineData("Группа[3].Ток", "Группа[3]", "Ток", 1)]
    [InlineData("Ток[0]", "", "Ток[0]", 1)]
    public void ParsesOnlyPositiveGroupSuffixOnLastSegment(string text, string folder, string label, int count)
    {
        var name = SignalName.Parse(text);
        Assert.Equal(text, name.FullName);
        Assert.Equal(folder, name.Folder);
        Assert.Equal(label, name.BaseName);
        Assert.Equal(count, name.TagCount);
    }

    [Theory]
    [InlineData(".Ток")]
    [InlineData("Ток.")]
    [InlineData("Цех..Ток")]
    [InlineData("Цех 1.Ток")]
    [InlineData("Ток[2147483648]")]
    public void RejectsInvalidName(string text) =>
        Assert.Throws<FormatException>(() => SignalName.Parse(text));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-5, 1)]
    [InlineData(10, -1)]
    [InlineData(10, 3)]
    public void RejectsInvalidGrid(int period, int step) =>
        Assert.ThrowsAny<ArgumentException>(() =>
            new SignalGrid(TimeSpan.FromMilliseconds(period), TimeSpan.FromMilliseconds(step)));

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
