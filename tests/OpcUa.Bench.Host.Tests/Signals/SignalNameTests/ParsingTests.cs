using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Tests.Signals.SignalNameTests;

public class ParsingTests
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
}
