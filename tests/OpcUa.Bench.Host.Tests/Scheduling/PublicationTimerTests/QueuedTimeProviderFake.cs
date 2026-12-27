using Microsoft.Extensions.Time.Testing;

namespace OpcUa.Bench.Host.Tests.Scheduling.PublicationTimerTests;

/// <summary>Ставит вызовы обработчиков в очередь, чтобы тест мог выполнить их после изменения срока.</summary>
internal sealed class QueuedTimeProviderFake : FakeTimeProvider
{
    private readonly Queue<Action> callbacks = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        base.CreateTimer(s => callbacks.Enqueue(() => callback(s)), state, dueTime, period);

    public void RunNextCallback() => callbacks.Dequeue()();
}
