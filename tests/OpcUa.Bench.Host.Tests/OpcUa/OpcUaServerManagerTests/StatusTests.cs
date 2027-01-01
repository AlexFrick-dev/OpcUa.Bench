namespace OpcUa.Bench.Host.Tests.OpcUa.OpcUaServerManagerTests;

/// <summary>
/// <para>Проверяет получение статусов OPC UA-серверов через <c>GetStatus</c> и <c>GetStatuses</c>.</para>
/// <para>
/// Менеджер хранит в памяти последний снимок для каждого сервера, включая снимки после ошибок запуска.
/// После смены состояния новые вызовы возвращают актуальные снимки, а ранее полученные сохраняют прежние значения.
/// </para>
/// </summary>
public sealed class StatusTests
{
    // Проверяет, что GetStatus возвращает сохранённый снимок статуса для запрошенного ID сервера.
    private void GetStatusReturnsSnapshotForRequestedServer()
    {
    }

    // Проверяет, что GetStatus возвращает null для ID, по которому ещё нет снимка.
    private void GetStatusReturnsNullWhenServerHasNoSnapshot()
    {
    }

    // Проверяет, что GetStatuses возвращает все сохранённые снимки, включая статусы после ошибок запуска.
    private void GetStatusesReturnsAllStoredSnapshotsIncludingStartupFailures()
    {
    }

    // Проверяет, что GetStatuses возвращает пустой список, пока менеджер не сохранил ни одного статуса.
    private void GetStatusesReturnsEmptyListWhenNoSnapshotsWereStored()
    {
    }

    // Проверяет, что после смены состояния новые вызовы возвращают актуальный статус, а прежние снимки сохраняют значения.
    private void StatusReadsReturnCurrentSnapshotsAndPreservePreviouslyReturnedSnapshots()
    {
    }
}
