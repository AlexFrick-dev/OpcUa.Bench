using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial record ManualSourceDefinition
{
    private readonly TimeSpan pointStep;
    private readonly ImmutableArray<SignalValue> points;
    private readonly InterpolationMode interpolation;

    public partial TimeSpan PointStep { get => pointStep; }
    public partial ImmutableArray<SignalValue> Points { get => points; }
    public partial InterpolationMode Interpolation { get => interpolation; }
    public override partial SignalDataType DataType => Points[0].DataType;

    public partial ManualSourceDefinition(TimeSpan pointStep, IEnumerable<SignalValue> points,
        InterpolationMode interpolation)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(pointStep, TimeSpan.Zero);
        if (!Enum.IsDefined(interpolation))
            throw new ArgumentOutOfRangeException(nameof(interpolation));

        this.points = points.ToImmutableArray();
        if (Points.IsEmpty || Points.Any(point => point.DataType != DataType))
            throw new ArgumentException("Нужен непустой набор опорных точек одного типа.", nameof(points));
        if (interpolation == InterpolationMode.Linear && DataType != SignalDataType.Double)
            throw new ArgumentException("Линейная интерполяция доступна только для Double.", nameof(interpolation));

        this.pointStep = pointStep;
        this.interpolation = interpolation;
    }
}
