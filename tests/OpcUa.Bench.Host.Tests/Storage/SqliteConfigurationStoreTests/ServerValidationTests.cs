using Microsoft.Data.Sqlite;

namespace OpcUa.Bench.Host.Tests.Storage.SqliteConfigurationStoreTests;

public sealed class ServerValidationTests : SqliteConfigurationStoreTestBase
{
    [Fact]
    public async Task RejectsDuplicateServerPort()
    {
        await store.SaveServerAsync(Server(4850), default);
        var error = await Assert.ThrowsAsync<SqliteException>(() => store.SaveServerAsync(Server(4850), default));
        Assert.Equal(2067, error.SqliteExtendedErrorCode);
        Assert.Single(await store.LoadServersAsync(default));
    }
}
