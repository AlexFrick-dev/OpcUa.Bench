namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет освобождение ресурсов менеджера через <c>DisposeAsync</c>.</para>
/// <para>
/// Менеджер отключает получателей всех работающих серверов. Для каждого инстанса он дожидается
/// завершения начатых вызовов <c>Submit</c>, освобождает инстанс и затем возвращает аренду конфигурации.
/// Освобождение менеджера завершается после освобождения всех инстансов и аренд.
/// </para>
/// </summary>
public sealed class DisposeTests
{
    // Проверяет, что менеджер отключает от планировщика получателей всех работающих серверов.
    private void DisconnectsPublicationSinksForAllRunningServers()
    {
    }

    // Проверяет, что менеджер дожидается завершения начатых вызовов Submit перед освобождением каждого инстанса.
    private void WaitsForInFlightSubmissionsBeforeDisposingEachServer()
    {
    }

    // Проверяет, что аренда каждого сервера возвращается после освобождения соответствующего инстанса.
    private void ReleasesEachConfigurationLeaseAfterItsServerIsDisposed()
    {
    }

    // Проверяет, что DisposeAsync менеджера завершается после освобождения всех инстансов и аренд.
    private void CompletesAfterAllServersAndLeasesAreReleased()
    {
    }
}
