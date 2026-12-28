namespace OpcUa.Bench.Host.Signals;

public readonly partial record struct SignalValue
{
    private readonly long bits;
    private readonly SignalDataType dataType;

    public partial SignalDataType DataType { get => dataType; }

    private SignalValue(SignalDataType dataType, long bits)
    {
        this.dataType = dataType;
        this.bits = bits;
    }

    public static partial SignalValue From(double value) => new(SignalDataType.Double, BitConverter.DoubleToInt64Bits(value));
    public static partial SignalValue From(bool value) => new(SignalDataType.Boolean, value ? 1 : 0);
    public static partial SignalValue From(int value) => new(SignalDataType.Int32, value);

    public partial double AsDouble() => DataType == SignalDataType.Double
        ? BitConverter.Int64BitsToDouble(bits) : throw WrongType();

    public partial bool AsBoolean() => DataType == SignalDataType.Boolean
        ? bits != 0 : throw WrongType();

    public partial int AsInt32() => DataType == SignalDataType.Int32
        ? (int)bits : throw WrongType();

    private InvalidOperationException WrongType() => new($"Тип отсчёта — {DataType}.");
}
