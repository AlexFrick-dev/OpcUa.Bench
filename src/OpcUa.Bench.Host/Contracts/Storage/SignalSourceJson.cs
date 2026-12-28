using OpcUa.Bench.Host.Signals.Sources;

namespace OpcUa.Bench.Host.Storage;

internal static partial class SignalSourceJson
{
    public static partial (string Kind, string Json) Write(SignalSourceDefinition source);
    public static partial SignalSourceDefinition Read(string kind, string json);
}
