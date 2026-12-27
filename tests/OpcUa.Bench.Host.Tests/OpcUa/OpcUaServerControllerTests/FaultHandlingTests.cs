using OpcUa.Bench.Host.OpcUa;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerControllerTests;

public sealed class FaultHandlingTests : OpcUaServerControllerTestBase
{
    // Проверяет, что ошибка публикации останавливает сервер только после отключения sink.
    [Fact]
    public async Task PublicationFaultIsReportedOnceAndStopsOnlyAfterSinkRemoval()
    {
        await controller.StartAsync(configuration, default);
        var server = Assert.Single(factory.Servers);
        var assignment = Assert.Single(schedulerMock.SetSignalsCalls);
        Assert.Equal([signal.Id], assignment.SignalIds);
        var sink = assignment.Sink;
        Parallel.For(0, 32, _ => sink.Submit(Guid.NewGuid(), [default]));
        var calls = server.Calls;
        sink.Submit(Guid.NewGuid(), [default]);
        Assert.Equal(calls, server.Calls);
        Assert.True(faults.Reader.TryRead(out var fault));
        Assert.False(faults.Reader.TryRead(out _));
        Assert.Equal(controller.Status.InstanceId, fault.InstanceId);
        Assert.False(server.Disposed);

        var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        schedulerMock.Drain = drained.Task;
        var handling = controller.HandleFaultAsync(fault, default);
        Assert.Equal(OpcUaServerState.Stopping, controller.Status.State);
        Assert.False(server.Disposed);
        var removal = schedulerMock.SetSignalsCalls[^1];
        Assert.Same(sink, removal.Sink);
        Assert.Empty(removal.SignalIds);
        drained.SetResult();
        await handling;
        Assert.True(server.Disposed);
        Assert.Equal(OpcUaServerState.Faulted, controller.Status.State);
        Assert.Equal(fault.Error.Message, controller.Status.Error);
    }

    // Проверяет, что fault старого экземпляра не останавливает новый экземпляр.
    [Fact]
    public async Task DelayedFaultCannotStopNewInstance()
    {
        await controller.StartAsync(configuration, default);
        var oldSink = Assert.Single(schedulerMock.SetSignalsCalls).Sink;
        oldSink.Submit(Guid.NewGuid(), [default]);
        Assert.True(faults.Reader.TryRead(out var oldFault));
        await controller.StopAsync(default);
        await controller.StartAsync(configuration, default);
        await controller.HandleFaultAsync(oldFault, default);

        Assert.NotEqual(oldFault.InstanceId, controller.Status.InstanceId);
        Assert.Equal(OpcUaServerState.Running, controller.Status.State);
        Assert.False(factory.Servers[1].Disposed);
        var newSink = schedulerMock.SetSignalsCalls[^1].Sink;
        newSink.Submit(Guid.NewGuid(), [default]);
        Assert.True(faults.Reader.TryRead(out var newFault));
        Assert.Equal(controller.Status.InstanceId, newFault.InstanceId);
        await controller.HandleFaultAsync(newFault, default);
        Assert.True(factory.Servers[1].Disposed);
    }
}
