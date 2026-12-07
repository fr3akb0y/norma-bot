using Microsoft.Data.Sqlite;
using Npgsql;

namespace Norma_Bot.Data;

public static class PostgresToSqliteMigrator
{
    private const string MigrationId = "postgres_to_sqlite_v1";

    private sealed record TableDefinition(
        string Name,
        params string[] Columns);

    private static readonly TableDefinition[] Tables =
    [
        new(
            "reaction_role_messages",
            "guild_id",
            "channel_id",
            "message_id"),

        new(
            "reaction_roles",
            "message_id",
            "emoji_key",
            "emoji_value",
            "role_id"),

        new(
            "hoyoverse_notification_config",
            "guild_id",
            "genshin_channel_id",
            "star_rail_channel_id",
            "zenless_channel_id",
            "genshin_role_id",
            "starrail_role_id",
            "zenless_role_id"),

        new(
            "hoyoverse_codes",
            "game",
            "code"),

        new(
            "hoyoverse_code_state",
            "game",
            "initialized"),

        new(
            "hoyoverse_event_warnings",
            "game",
            "event_id",
            "end_unix"),

        new(
            "game_notification_config",
            "guild_id",
            "game",
            "channel_id",
            "role_id"),

        new(
            "game_codes",
            "game",
            "code"),

        new(
            "game_code_state",
            "game",
            "initialized"),

        new(
            "game_event_warnings",
            "game",
            "event_id",
            "end_unix")
    ];

    public static async Task MigrateAsync(
        string postgresUrl,
        string sqliteConnectionString,
        CancellationToken cancellationToken = default)
    {
        await using var sqlite =
            new SqliteConnection(sqliteConnectionString);

        await sqlite.OpenAsync(cancellationToken);

        await CreateMigrationTableAsync(
            sqlite,
            cancellationToken);

        if (await HasAlreadyMigratedAsync(
                sqlite,
                cancellationToken))
        {
            Console.WriteLine(
                "Postgres -> SQLite migration was already completed. Skipping.");

            return;
        }

        string postgresConnectionString =
            NormalizePostgresConnectionString(postgresUrl);

        await using var postgres =
            new NpgsqlConnection(postgresConnectionString);

        Console.WriteLine(
            "Connecting to old PostgreSQL database...");

        await postgres.OpenAsync(cancellationToken);

        Console.WriteLine(
            "Connected. Starting PostgreSQL -> SQLite migration.");

        using var transaction =
            sqlite.BeginTransaction();

        try
        {
            foreach (var table in Tables)
            {
                int copied = await CopyTableAsync(
                    postgres,
                    sqlite,
                    transaction,
                    table,
                    cancellationToken);

                Console.WriteLine(
                    $"Migrated {copied} row(s) from {table.Name}.");
            }

            await using var markerCommand =
                new SqliteCommand(
                    """
                    INSERT INTO migration_history
                        (migration_id, completed_at)
                    VALUES
                        ($migrationId, $completedAt);
                    """,
                    sqlite,
                    transaction);

            markerCommand.Parameters.AddWithValue(
                "$migrationId",
                MigrationId);

            markerCommand.Parameters.AddWithValue(
                "$completedAt",
                DateTimeOffset.UtcNow.ToString("O"));

            await markerCommand.ExecuteNonQueryAsync(
                cancellationToken);

            transaction.Commit();

            Console.WriteLine(
                "========================================");

            Console.WriteLine(
                "PostgreSQL -> SQLite migration completed successfully.");

            Console.WriteLine(
                "========================================");
        }
        catch
        {
            transaction.Rollback();

            Console.WriteLine(
                "Migration failed. SQLite changes were rolled back.");

            throw;
        }
    }

    private static async Task<int> CopyTableAsync(
        NpgsqlConnection postgres,
        SqliteConnection sqlite,
        SqliteTransaction transaction,
        TableDefinition table,
        CancellationToken cancellationToken)
    {
        string columns = string.Join(
            ", ",
            table.Columns.Select(x => $"\"{x}\""));

        string selectSql =
            $"SELECT {columns} FROM \"{table.Name}\";";

        await using var selectCommand =
            new NpgsqlCommand(
                selectSql,
                postgres);

        await using var reader =
            await selectCommand.ExecuteReaderAsync(
                cancellationToken);

        int rowCount = 0;

        while (await reader.ReadAsync(cancellationToken))
        {
            string parameterNames = string.Join(
                ", ",
                table.Columns.Select(
                    (_, index) => $"$p{index}"));

            string insertSql =
                $"""
                 INSERT OR REPLACE INTO "{table.Name}"
                     ({columns})
                 VALUES
                     ({parameterNames});
                 """;

            await using var insertCommand =
                new SqliteCommand(
                    insertSql,
                    sqlite,
                    transaction);

            for (int i = 0; i < table.Columns.Length; i++)
            {
                object value;

                if (reader.IsDBNull(i))
                {
                    value = DBNull.Value;
                }
                else
                {
                    value = reader.GetValue(i);

                    // SQLite stores booleans as integers.
                    if (value is bool boolean)
                    {
                        value = boolean ? 1 : 0;
                    }
                }

                insertCommand.Parameters.AddWithValue(
                    $"$p{i}",
                    value);
            }

            await insertCommand.ExecuteNonQueryAsync(
                cancellationToken);

            rowCount++;
        }

        return rowCount;
    }

    private static async Task CreateMigrationTableAsync(
        SqliteConnection sqlite,
        CancellationToken cancellationToken)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS migration_history
            (
                migration_id TEXT PRIMARY KEY,
                completed_at TEXT NOT NULL
            );
            """;

        await using var command =
            new SqliteCommand(sql, sqlite);

        await command.ExecuteNonQueryAsync(
            cancellationToken);
    }

    private static async Task<bool> HasAlreadyMigratedAsync(
        SqliteConnection sqlite,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM migration_history
            WHERE migration_id = $migrationId;
            """;

        await using var command =
            new SqliteCommand(sql, sqlite);

        command.Parameters.AddWithValue(
            "$migrationId",
            MigrationId);

        long count = (long)(
            await command.ExecuteScalarAsync(
                cancellationToken)
            ?? 0L);

        return count > 0;
    }

    private static string NormalizePostgresConnectionString(
        string connectionString)
    {
        if (!connectionString.StartsWith(
                "postgres://",
                StringComparison.OrdinalIgnoreCase) &&
            !connectionString.StartsWith(
                "postgresql://",
                StringComparison.OrdinalIgnoreCase))
        {
            return connectionString;
        }

        var uri = new Uri(connectionString);

        string[] userInfo =
            uri.UserInfo.Split(':', 2);

        var builder =
            new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,

                Port = uri.IsDefaultPort
                    ? 5432
                    : uri.Port,

                Username = Uri.UnescapeDataString(
                    userInfo[0]),

                Password = userInfo.Length > 1
                    ? Uri.UnescapeDataString(
                        userInfo[1])
                    : string.Empty,

                Database = Uri.UnescapeDataString(
                    uri.AbsolutePath.TrimStart('/'))
            };

        return builder.ConnectionString;
    }
}