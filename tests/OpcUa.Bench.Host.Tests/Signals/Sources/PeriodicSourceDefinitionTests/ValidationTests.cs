using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Tests.Signals.Sources.PeriodicSourceDefinitionTests;

public class ValidationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void RejectsInvalidCycles(int cycles) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SineSourceDefinition(1, 0, cycles));
}
