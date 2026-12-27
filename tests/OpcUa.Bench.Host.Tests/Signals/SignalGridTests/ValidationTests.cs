using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Tests.Signals.SignalGridTests;

public class ValidationTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-5, 1)]
    [InlineData(10, -1)]
    [InlineData(10, 3)]
    public void RejectsInvalidGrid(int period, int step) =>
        Assert.ThrowsAny<ArgumentException>(() =>
            new SignalGrid(TimeSpan.FromMilliseconds(period), TimeSpan.FromMilliseconds(step)));
}
