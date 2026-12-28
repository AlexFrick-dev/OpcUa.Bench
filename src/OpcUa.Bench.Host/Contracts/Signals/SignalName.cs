namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalName
{
    public partial string FullName { get; }
    public partial string Folder { get; }
    public partial string BaseName { get; }
    public partial int TagCount { get; }

    public static partial SignalName Parse(string fullName);

    public override string ToString() => FullName;
}
