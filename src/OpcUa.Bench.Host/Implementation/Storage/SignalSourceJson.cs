using System.Text.Json;
using System.Text.Json.Serialization;
using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Storage;

internal static partial class SignalSourceJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    // Храним исходные точки в их типе, независимо от шага генерации сигнала.
    private sealed partial record Manual<T>
    {
        private readonly long pointStepTicks;
        private readonly InterpolationMode interpolation;
        private readonly T[] points;

        public partial long PointStepTicks { get => pointStepTicks; }
        public partial InterpolationMode Interpolation { get => interpolation; }
        public partial T[] Points { get => points; }

        public partial Manual(long pointStepTicks, InterpolationMode interpolation, T[] points)
        {
            this.pointStepTicks = pointStepTicks;
            this.interpolation = interpolation;
            this.points = points;
        }
    }

    public static partial (string Kind, string Json) Write(SignalSourceDefinition source) => source switch
    {
        ConstantSourceDefinition constant => ("constant", JsonSerializer.Serialize(constant, Options)),
        SineSourceDefinition sine => ("sine", JsonSerializer.Serialize(sine, Options)),
        SawSourceDefinition saw => ("saw", JsonSerializer.Serialize(saw, Options)),
        ManualSourceDefinition manual => manual.DataType switch
        {
            SignalDataType.Double => ("manual-double", WriteManual(manual, p => p.AsDouble())),
            SignalDataType.Boolean => ("manual-boolean", WriteManual(manual, p => p.AsBoolean())),
            SignalDataType.Int32 => ("manual-int32", WriteManual(manual, p => p.AsInt32())),
            _ => throw new NotSupportedException($"Неизвестный тип точек {manual.DataType}.")
        },
        _ => throw new NotSupportedException($"Неизвестный источник {source.GetType().Name}.")
    };

    public static partial SignalSourceDefinition Read(string kind, string json) => kind switch
    {
        "constant" => Deserialize<ConstantSourceDefinition>(json),
        "sine" => Deserialize<SineSourceDefinition>(json),
        "saw" => Deserialize<SawSourceDefinition>(json),
        "manual-double" => ReadManual<double>(json, SignalValue.From),
        "manual-boolean" => ReadManual<bool>(json, SignalValue.From),
        "manual-int32" => ReadManual<int>(json, SignalValue.From),
        _ => throw new InvalidDataException($"Неизвестный источник в базе данных: {kind}.")
    };

    private static string WriteManual<T>(ManualSourceDefinition source, Func<SignalValue, T> convert) =>
        JsonSerializer.Serialize(new Manual<T>(source.PointStep.Ticks, source.Interpolation,
            source.Points.Select(convert).ToArray()), Options);

    private static ManualSourceDefinition ReadManual<T>(string json, Func<T, SignalValue> convert)
    {
        var manual = Deserialize<Manual<T>>(json);
        return new ManualSourceDefinition(TimeSpan.FromTicks(manual.PointStepTicks),
            manual.Points.Select(convert), manual.Interpolation);
    }

    private static T Deserialize<T>(string json) where T : class =>
        JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new InvalidDataException("Параметры источника отсутствуют.");
}
