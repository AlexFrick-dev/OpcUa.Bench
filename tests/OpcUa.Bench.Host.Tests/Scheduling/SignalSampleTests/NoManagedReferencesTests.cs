using System.Runtime.CompilerServices;
using OpcUa.Bench.Host.Scheduling;

namespace OpcUa.Bench.Host.Tests.Scheduling.SignalSampleTests;

public class NoManagedReferencesTests
{
    [Fact]
    public void BatchElementContainsNoManagedReferences() =>
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<SignalSample>());
}
