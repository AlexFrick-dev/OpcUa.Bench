namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет поведение менеджера при перезапуске OPC UA-сервера.</para>
/// <para>
/// Менеджер останавливает прежний инстанс и возвращает его аренду, затем запускает новый инстанс
/// с актуальным снимком сохранённой конфигурации. После подключения к публикациям команда возвращает
/// снимок статуса <c>Running</c>. Принятая команда выполняется до завершения, даже если вызывающий код отменил ожидание.
/// </para>
/// </summary>
public sealed class RestartTests
{
    // Проверяет, что менеджер запрашивает новую аренду после остановки прежнего инстанса и возврата его аренды.
    private void WaitsForPreviousServerToStopAndReleaseLeaseBeforeAcquiringNewLease()
    {
    }

    // Проверяет, что менеджер получает новую аренду по тому же ID сервера и передаёт фабрике актуальный снимок.
    private void StartsReplacementServerWithCurrentSavedConfiguration()
    {
    }

    // Проверяет, что менеджер подключает новый инстанс к публикациям по ID сигналов из нового результата фабрики.
    private void ConnectsReplacementServerToSignalsReturnedByFactory()
    {
    }

    // Проверяет, что команда возвращает снимок статуса Running после подключения нового инстанса.
    private void ReturnsRunningStatusAfterReplacementServerConnectsToPublications()
    {
    }

    // Проверяет, что принятая команда перезапуска завершается после отмены ожидания вызывающим кодом.
    private void CompletesAcceptedRestartAfterCallerCancelsWait()
    {
    }
}
