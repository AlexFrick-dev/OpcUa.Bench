using System.Text.Json;
using Microsoft.Data.Sqlite;
using OpcUa.Bench.Host.OpcUa;
using OpcUa.Bench.Host.Signals;

namespace OpcUa.Bench.Host.Storage;

public sealed partial class SqliteConfigurationStore : IConfigurationStore
{
    private readonly string databasePath;
    private readonly string connectionString;

    public partial SqliteConfigurationStore(string databasePath)
    {
        this.databasePath = Path.GetFullPath(databasePath);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = this.databasePath,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
    }

    public partial void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS signals (
                id TEXT PRIMARY KEY NOT NULL,
                full_name TEXT NOT NULL COLLATE ordinal_ignore_case UNIQUE,
                period_ticks INTEGER NOT NULL,
                sample_step_ticks INTEGER NOT NULL,
                submit_interval_ticks INTEGER NOT NULL,
                source_kind TEXT NOT NULL,
                source_json TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS servers (
                id TEXT PRIMARY KEY NOT NULL,
                port INTEGER NOT NULL UNIQUE CHECK (port BETWEEN 1 AND 65535),
                max_notifications INTEGER NOT NULL CHECK (max_notifications > 0),
                queue_size INTEGER NOT NULL CHECK (queue_size > 0),
                folders_json TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS server_signals (
                server_id TEXT NOT NULL REFERENCES servers(id) ON DELETE CASCADE,
                signal_id TEXT NOT NULL REFERENCES signals(id) ON DELETE CASCADE,
                PRIMARY KEY (server_id, signal_id)
            );

            CREATE INDEX IF NOT EXISTS ix_server_signals_signal ON server_signals(signal_id);
            """;
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public async partial Task<IReadOnlyList<SignalDefinition>> LoadSignalsAsync(CancellationToken cancellationToken)
    {
        using var connection = OpenConnection(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, full_name, period_ticks, sample_step_ticks, submit_interval_ticks, source_kind, source_json
            FROM signals ORDER BY full_name;
            """;
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var signals = new List<SignalDefinition>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var grid = new SignalGrid(TimeSpan.FromTicks(reader.GetInt64(2)), TimeSpan.FromTicks(reader.GetInt64(3)));
            signals.Add(new SignalDefinition(reader.GetGuid(0), SignalName.Parse(reader.GetString(1)), grid,
                TimeSpan.FromTicks(reader.GetInt64(4)), SignalSourceJson.Read(reader.GetString(5), reader.GetString(6))));
        }
        return signals;
    }

    public partial Task SaveSignalAsync(SignalDefinition signal, CancellationToken cancellationToken) =>
        SaveSignalsAsync([signal], cancellationToken);

    public async partial Task SaveSignalsAsync(IReadOnlyList<SignalDefinition> signals, CancellationToken cancellationToken)
    {
        using var connection = OpenConnection(cancellationToken);
        using var transaction = connection.BeginTransaction();
        foreach (var signal in signals)
            await WriteSignalAsync(connection, transaction, signal, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    private static async Task WriteSignalAsync(SqliteConnection connection, SqliteTransaction transaction,
        SignalDefinition signal, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO signals (id, full_name, period_ticks, sample_step_ticks, submit_interval_ticks,
                                 source_kind, source_json)
            VALUES ($id, $name, $period, $step, $submit, $kind, $source)
            ON CONFLICT(id) DO UPDATE SET
                full_name = excluded.full_name,
                period_ticks = excluded.period_ticks,
                sample_step_ticks = excluded.sample_step_ticks,
                submit_interval_ticks = excluded.submit_interval_ticks,
                source_kind = excluded.source_kind,
                source_json = excluded.source_json;
            """;
        var (kind, json) = SignalSourceJson.Write(signal.Source);
        command.Parameters.AddWithValue("$id", signal.Id.ToString());
        command.Parameters.AddWithValue("$name", signal.Name.FullName);
        command.Parameters.AddWithValue("$period", signal.Grid.Period.Ticks);
        command.Parameters.AddWithValue("$step", signal.Grid.SampleStep.Ticks);
        command.Parameters.AddWithValue("$submit", signal.SubmitInterval.Ticks);
        command.Parameters.AddWithValue("$kind", kind);
        command.Parameters.AddWithValue("$source", json);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public partial Task DeleteSignalAsync(Guid signalId, CancellationToken cancellationToken) =>
        DeleteAsync("DELETE FROM signals WHERE id = $id;", signalId, cancellationToken);

    public async partial Task<IReadOnlyList<OpcUaServerConfiguration>> LoadServersAsync(CancellationToken cancellationToken)
    {
        using var connection = OpenConnection(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, port, max_notifications, queue_size, folders_json,
                   (SELECT json_group_array(signal_id) FROM server_signals WHERE server_id = servers.id)
            FROM servers ORDER BY port;
            """;
        using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var servers = new List<OpcUaServerConfiguration>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var selection = new SignalSelection(JsonSerializer.Deserialize<Guid[]>(reader.GetString(5))!,
                JsonSerializer.Deserialize<string[]>(reader.GetString(4))!);
            servers.Add(new OpcUaServerConfiguration(reader.GetGuid(0), reader.GetInt32(1),
                checked((uint)reader.GetInt64(2)), checked((uint)reader.GetInt64(3)), selection));
        }
        return servers;
    }

    public async partial Task SaveServerAsync(OpcUaServerConfiguration server, CancellationToken cancellationToken)
    {
        using var connection = OpenConnection(cancellationToken);
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO servers (id, port, max_notifications, queue_size, folders_json)
            VALUES ($id, $port, $limit, $queue, $folders)
            ON CONFLICT(id) DO UPDATE SET
                port = excluded.port,
                max_notifications = excluded.max_notifications,
                queue_size = excluded.queue_size,
                folders_json = excluded.folders_json;

            DELETE FROM server_signals WHERE server_id = $id;
            INSERT INTO server_signals (server_id, signal_id)
            SELECT $id, value FROM json_each($signals);
            """;
        command.Parameters.AddWithValue("$id", server.Id.ToString());
        command.Parameters.AddWithValue("$port", server.Port);
        command.Parameters.AddWithValue("$limit", (long)server.MaxNotificationsPerPublish);
        command.Parameters.AddWithValue("$queue", (long)server.NotificationQueueSize);
        command.Parameters.AddWithValue("$folders", JsonSerializer.Serialize(server.Selection.FolderPaths));
        command.Parameters.AddWithValue("$signals", JsonSerializer.Serialize(server.Selection.SignalIds));
        await command.ExecuteNonQueryAsync(cancellationToken);
        transaction.Commit();
    }

    public partial Task DeleteServerAsync(Guid serverId, CancellationToken cancellationToken) =>
        DeleteAsync("DELETE FROM servers WHERE id = $id;", serverId, cancellationToken);

    private async Task DeleteAsync(string sql, Guid id, CancellationToken cancellationToken)
    {
        using var connection = OpenConnection(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private SqliteConnection OpenConnection(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            connection.CreateCollation("ordinal_ignore_case", StringComparer.OrdinalIgnoreCase.Compare);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
