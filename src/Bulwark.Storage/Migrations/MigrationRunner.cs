using Bulwark.Core.Hosting;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Bulwark.Storage.Migrations;

/// <summary>按 ADR-0005 §5 执行迁移：版本与校验和检查 → 备份 → 每个迁移一个事务。</summary>
public sealed partial class MigrationRunner(
    SqliteConnectionFactory connectionFactory,
    IMigrationSource source,
    IAppPaths paths,
    TimeProvider timeProvider,
    ILogger<MigrationRunner> logger)
{
    private const int BackupsToKeep = 3;

    public async Task<MigrationResult> RunAsync(CancellationToken cancellationToken)
    {
        var migrations = source.GetMigrations().OrderBy(m => m.Version).ToList();
        var knownVersion = migrations.Count == 0 ? 0 : migrations[^1].Version;

        await using var connection = await connectionFactory.OpenAsync(cancellationToken);

        // 持久化设置，不能在事务内执行，所以不写在迁移脚本里
        await ExecuteScalarAsync(connection, "PRAGMA journal_mode = WAL;", cancellationToken);

        var isEmpty = !await TableExistsAsync(connection, "schema_migrations", cancellationToken);
        var applied = isEmpty
            ? new Dictionary<int, string>()
            : await ReadAppliedAsync(connection, cancellationToken);
        var currentVersion = applied.Count == 0 ? 0 : applied.Keys.Max();

        if (currentVersion > knownVersion)
        {
            throw new MigrationException(
                $"Database schema version {currentVersion} is newer than the highest version {knownVersion} known to this program.");
        }

        foreach (var (version, checksum) in applied)
        {
            var migration = migrations.FirstOrDefault(m => m.Version == version)
                ?? throw new MigrationException($"Database has migration {version} applied but this program does not contain it.");
            if (!string.Equals(migration.Checksum, checksum, StringComparison.Ordinal))
            {
                throw new MigrationException(
                    $"Checksum of applied migration {version} ({migration.Name}) does not match the embedded script; applied migrations must never be modified.");
            }
        }

        var pending = migrations.Where(m => m.Version > currentVersion).ToList();
        if (pending.Count == 0)
        {
            return new MigrationResult(currentVersion, currentVersion, [], null);
        }

        string? backupPath = null;
        if (!isEmpty)
        {
            backupPath = await BackupAsync(connection, currentVersion, cancellationToken);
        }

        var appliedVersions = new List<int>();
        foreach (var migration in pending)
        {
            await ApplyAsync(connection, migration, cancellationToken);
            appliedVersions.Add(migration.Version);
            LogApplied(migration.Version, migration.Name);
        }

        return new MigrationResult(currentVersion, pending[^1].Version, appliedVersions, backupPath);
    }

    private static async Task<object?> ExecuteScalarAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private static async Task<bool> TableExistsAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    private static async Task<Dictionary<int, string>> ReadAppliedAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, string>();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT version, checksum FROM schema_migrations;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result[reader.GetInt32(0)] = reader.GetString(1);
        }

        return result;
    }

    private async Task<string> BackupAsync(SqliteConnection connection, int currentVersion, CancellationToken cancellationToken)
    {
        var backupPath = $"{paths.DatabasePath}.bak-v{currentVersion}";
        if (File.Exists(backupPath))
        {
            File.Delete(backupPath);
        }

        var destinationString = new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();

        await using (var destination = new SqliteConnection(destinationString))
        {
            await destination.OpenAsync(cancellationToken);
            connection.BackupDatabase(destination);
        }

        PruneBackups();
        LogBackedUp(backupPath);
        return backupPath;
    }

    private void PruneBackups()
    {
        var directory = Path.GetDirectoryName(paths.DatabasePath);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        var prefix = Path.GetFileName(paths.DatabasePath) + ".bak-v";
        var backups = Directory.EnumerateFiles(directory, prefix + "*")
            .Select(file => (File: file, Version: int.TryParse(
                Path.GetFileName(file)[prefix.Length..],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var v) ? v : -1))
            .Where(b => b.Version >= 0)
            .OrderByDescending(b => b.Version)
            .Skip(BackupsToKeep);

        foreach (var backup in backups)
        {
            File.Delete(backup.File);
        }
    }

    private async Task ApplyAsync(SqliteConnection connection, Migration migration, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

            await using (var script = connection.CreateCommand())
            {
                script.Transaction = transaction;
                script.CommandText = migration.Sql;
                await script.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var record = connection.CreateCommand())
            {
                record.Transaction = transaction;
                record.CommandText =
                    "INSERT INTO schema_migrations (version, name, checksum, applied_at) VALUES ($version, $name, $checksum, $appliedAt);";
                record.Parameters.AddWithValue("$version", migration.Version);
                record.Parameters.AddWithValue("$name", migration.Name);
                record.Parameters.AddWithValue("$checksum", migration.Checksum);
                record.Parameters.AddWithValue("$appliedAt", UnixMillis.ToUnixMs(timeProvider.GetUtcNow()));
                await record.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (SqliteException ex)
        {
            throw new MigrationException($"Migration {migration.Version} ({migration.Name}) failed and was rolled back.", ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied database migration {Version} ({Name})")]
    private partial void LogApplied(int version, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Backed up database to {BackupPath} before migrating")]
    private partial void LogBackedUp(string backupPath);
}
