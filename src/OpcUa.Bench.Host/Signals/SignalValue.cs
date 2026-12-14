namespace OpcUa.Bench.Host.Signals;

public enum SignalDataType
{
    Double,
    Boolean,
    Int32
}

public readonly record struct SignalValue
{
    private readonly long bits;

    public SignalDataType DataType { get; }

    private SignalValue(SignalDataType dataType, long bits)
    {
        DataType = dataType;
        this.bits = bits;
    }

    public static SignalValue From(double value) => new(SignalDataType.Double, BitConverter.DoubleToInt64Bits(value));
    public static SignalValue From(bool value) => new(SignalDataType.Boolean, value ? 1 : 0);
    public static SignalValue From(int value) => new(SignalDataType.Int32, value);

    public double AsDouble() => DataType == SignalDataType.Double
        ? BitConverter.Int64BitsToDouble(bits) : throw WrongType();

    public bool AsBoolean() => DataType == SignalDataType.Boolean
        ? bits != 0 : throw WrongType();

    public int AsInt32() => DataType == SignalDataType.Int32
        ? (int)bits : throw WrongType();

    private InvalidOperationException WrongType() => new($"Тип отсчёта — {DataType}.");
}
