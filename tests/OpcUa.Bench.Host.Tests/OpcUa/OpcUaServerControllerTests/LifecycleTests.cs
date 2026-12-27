using OpcUa.Bench.Host.OpcUa;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerControllerTests;

public sealed class LifecycleTests : OpcUaServerControllerTestBase
{
    // Проверяет, что удаление ждёт запуска, отключает sink и запрещает последующий перезапуск.
    [Fact]
    public async Task DeleteWaitsForStartupAndPreventsQueuedRestart()
    {
        await store.SaveServerAsync(configuration, default);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Ready = ready.Task;
        var start = controller.StartAsync(configuration, default);
        var deletion = controller.DeleteAsync(store, default);
        Assert.Equal(OpcUaServerState.Starting, controller.Status.State);
        Assert.False(deletion.IsCompleted);
        Assert.Empty(schedulerMock.SetSignalsCalls);
        ready.SetResult();
        await Task.WhenAll(start, deletion);

        Assert.True(Assert.Single(factory.Servers).Disposed);
        Assert.Collection(schedulerMock.SetSignalsCalls,
            call => Assert.Equal([signal.Id], call.SignalIds),
            call => Assert.Empty(call.SignalIds));
        Assert.Empty(await store.LoadServersAsync(default));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => controller.StartAsync(configuration, default));
    }

    // Проверяет, что повторный запуск во время старта создаёт и назначает только один экземпляр.
    [Fact]
    public async Task RepeatedStartDuringStartupCreatesOnlyOneInstance()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Ready = ready.Task;
        var first = controller.StartAsync(configuration, default);
        var second = controller.StartAsync(configuration, default);
        Assert.False(second.IsCompleted);
        Assert.Empty(schedulerMock.SetSignalsCalls);
        ready.SetResult();
        await Task.WhenAll(first, second);
        Assert.Single(factory.Servers);
        var assignment = Assert.Single(schedulerMock.SetSignalsCalls);
        Assert.Equal([signal.Id], assignment.SignalIds);
        await controller.StopAsync(default);
        Assert.Empty(schedulerMock.SetSignalsCalls[^1].SignalIds);
    }

    // Проверяет, что отказ планировщика освобождает уже запущенный сервер.
    [Fact]
    public async Task FailedAssignmentReleasesTheServer()
    {
        schedulerMock.FailAssignment = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.StartAsync(configuration, default));
        Assert.True(Assert.Single(factory.Servers).Disposed);
        Assert.Equal(OpcUaServerState.Faulted, controller.Status.State);
        Assert.Equal([signal.Id], Assert.Single(schedulerMock.SetSignalsCalls).SignalIds);
    }
}
