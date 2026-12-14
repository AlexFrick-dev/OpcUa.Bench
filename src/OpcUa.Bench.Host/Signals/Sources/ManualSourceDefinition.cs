using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals.Sources;

public enum InterpolationMode
{
    Previous,
    Linear
}

public sealed record ManualSourceDefinition : SignalSourceDefinition
{
    public TimeSpan PointStep { get; }
    public ImmutableArray<SignalValue> Points { get; }
    public InterpolationMode Interpolation { get; }
    public override SignalDataType DataType => Points[0].DataType;

    public ManualSourceDefinition(TimeSpan pointStep, IEnumerable<SignalValue> points,
        InterpolationMode interpolation = InterpolationMode.Previous)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(pointStep, TimeSpan.Zero);
        if (!Enum.IsDefined(interpolation))
            throw new ArgumentOutOfRangeException(nameof(interpolation));

        Points = points.ToImmutableArray();
        if (Points.IsEmpty || Points.Any(point => point.DataType != DataType))
            throw new ArgumentException("Нужен непустой набор опорных точек одного типа.", nameof(points));
        if (interpolation == InterpolationMode.Linear && DataType != SignalDataType.Double)
            throw new ArgumentException("Линейная интерполяция доступна только для Double.", nameof(interpolation));

        PointStep = pointStep;
        Interpolation = interpolation;
    }
}
