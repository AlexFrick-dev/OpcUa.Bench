using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Tests.Signals.SignalValueTests;

public class ConversionTests
{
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
}
