namespace OpcUa.Bench.Host.Signals;

public readonly partial record struct SignalValue
{
    public partial SignalDataType DataType { get; }

    public static partial SignalValue From(double value);
    public static partial SignalValue From(bool value);
    public static partial SignalValue From(int value);

    public partial double AsDouble();
    public partial bool AsBoolean();
    public partial int AsInt32();
}
