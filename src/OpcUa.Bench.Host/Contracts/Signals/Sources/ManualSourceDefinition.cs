using System.Collections.Immutable;

namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial record ManualSourceDefinition : SignalSourceDefinition
{
    public partial TimeSpan PointStep { get; }
    public partial ImmutableArray<SignalValue> Points { get; }
    public partial InterpolationMode Interpolation { get; }
    public override SignalDataType DataType => Points[0].DataType;

    public partial ManualSourceDefinition(TimeSpan pointStep, IEnumerable<SignalValue> points,
        InterpolationMode interpolation = InterpolationMode.Previous);
}
