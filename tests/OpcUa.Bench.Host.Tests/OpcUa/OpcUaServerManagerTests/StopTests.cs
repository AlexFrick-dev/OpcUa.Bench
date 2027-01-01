using OpcUa.Bench.Host.OpcUa;
using static OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests.ManagerTestSetup;

namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет поведение менеджера при остановке OPC UA-сервера.</para>
/// <para>
/// Менеджер отключает получателя от публикаций и дожидается завершения начатых вызовов <c>Submit</c>.
/// Затем он освобождает инстанс сервера, возвращает аренду конфигурации и выдаёт снимок статуса <c>Stopped</c>.
/// Принятая команда выполняется до завершения, даже если вызывающий код отменил ожидание.
/// </para>
/// </summary>
public sealed class StopTests
{
    // Проверяет поведение StopAsync для сервера, который ещё не запускали.
    [Fact]
    public async Task HandlesStopWhenServerHasNotStarted()
    {
        var serverId = Guid.NewGuid();
        var manager = CreateManager();

        var status = await manager.StopAsync(serverId, default).WaitAsync(TestTimeout);

        Assert.Equal(serverId, status.ServerId);
        Assert.Equal(OpcUaServerState.Stopped, status.State);
    }

    // Проверяет, что планировщик получает того же получателя, которого подключили при запуске, с пустым списком ID.
    private void DisconnectsOriginalPublicationSinkByPassingEmptySignalIds()
    {
    }

    // Проверяет, что освобождение инстанса начинается после отключения получателя и завершения начатых вызовов Submit.
    private void WaitsForPublicationDisconnectionBeforeDisposingServer()
    {
    }

    // Проверяет, что менеджер вызывает DisposeAsync у инстанса и дожидается завершения.
    private void AwaitsServerDisposal()
    {
    }

    // Проверяет, что менеджер возвращает аренду конфигурации после освобождения инстанса.
    private void ReleasesConfigurationLeaseAfterServerDisposal()
    {
    }

    // Проверяет, что команда возвращает снимок статуса Stopped после возврата аренды.
    private void ReturnsStoppedStatusAfterConfigurationLeaseIsReleased()
    {
    }

    // Проверяет, что принятая команда остановки завершается после отмены ожидания вызывающим кодом.
    private void CompletesAcceptedStopAfterCallerCancelsWait()
    {
    }
}
