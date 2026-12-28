using OpcUa.Bench.Host.Signals;
using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Storage;

internal static partial class SignalSourceJson
{
    public static partial (string Kind, string Json) Write(SignalSourceDefinition source);
    public static partial SignalSourceDefinition Read(string kind, string json);

    private sealed partial record Manual<T>
    {
        public partial long PointStepTicks { get; }
        public partial InterpolationMode Interpolation { get; }
        public partial T[] Points { get; }
        public partial Manual(long pointStepTicks, InterpolationMode interpolation, T[] points);
    }
}
