namespace OpcUa.Bench.Host.Scheduling;

public sealed partial class PublicationTimer : IDisposable
{
    public partial void SetDeadline(TimeSpan deadline);
    public partial void Disable();
    public partial void Dispose();
}
