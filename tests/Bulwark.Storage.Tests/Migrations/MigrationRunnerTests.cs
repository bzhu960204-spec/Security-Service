using Bulwark.Storage.Migrations;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Storage.Tests.Migrations;

public sealed class MigrationRunnerTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static MigrationRunner CreateRunner(StorageTestContext context, IMigrationSource source) =>
        new(context.Factory, source, context.Paths, context.Time, NullLogger<MigrationRunner>.Instance);

    private static Migration InitMigration() => new EmbeddedMigrationSource().GetMigrations().Single(m => m.Version == 1);

    [Fact]
    public async Task RunAsync_EmptyDatabase_AppliesInitAndEnablesWal()
    {
        using var context = new StorageTestContext();
        var runner = CreateRunner(context, new EmbeddedMigrationSource());

        var result = await runner.RunAsync(Ct);

        Assert.Equal(0, result.FromVersion);
        Assert.Equal(3, result.ToVersion);
        Assert.Equal([1, 2, 3], result.Applied);
        Assert.Null(result.BackupPath);
        Assert.Equal(3, await context.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('schema_migrations', 'settings', 'events')", Ct));
        Assert.Equal(2, await context.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('ix_events_occurred_at', 'ix_events_category_occurred_at')", Ct));
        Assert.Equal(1, await context.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'mutations'", Ct));
        Assert.Equal(1, await context.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'ix_mutations_status_id'", Ct));
        Assert.Equal(2, await context.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('process_activity', 'network_activity')", Ct));
        Assert.Equal(4, await context.ScalarAsync<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name IN ('ix_process_activity_occurred_at', 'ix_process_activity_image', 'ix_network_activity_occurred_at', 'ix_network_activity_image')", Ct));
        Assert.Equal("wal", await context.ScalarAsync<string>("PRAGMA journal_mode;", Ct));
        Assert.Equal(3, await context.ScalarAsync<int>("SELECT COUNT(*) FROM schema_migrations", Ct));
    }

    [Fact]
    public async Task RunAsync_RunTwice_SecondRunAppliesNothingAndCreatesNoBackup()
    {
        using var context = new StorageTestContext();
        var runner = CreateRunner(context, new EmbeddedMigrationSource());
        await runner.RunAsync(Ct);

        var second = await runner.RunAsync(Ct);

        Assert.Empty(second.Applied);
        Assert.Equal(3, second.FromVersion);
        Assert.Equal(3, second.ToVersion);
        Assert.Null(second.BackupPath);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(context.Paths.DatabasePath)!, "*.bak-v*"));
    }

    [Fact]
    public async Task RunAsync_AppliedScriptWasModified_ThrowsMigrationException()
    {
        using var context = new StorageTestContext();
        await CreateRunner(context, new ListMigrationSource(InitMigration())).RunAsync(Ct);
        var tampered = InitMigration() with { Sql = InitMigration().Sql + "\n-- tampered\n" };

        var exception = await Assert.ThrowsAsync<MigrationException>(
            () => CreateRunner(context, new ListMigrationSource(tampered)).RunAsync(Ct));

        Assert.Contains("Checksum", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Checksum_OnlyLineEndingsDiffer_IsEqual()
    {
        var lf = new Migration(1, "init", "CREATE TABLE a (id INTEGER);\nCREATE TABLE b (id INTEGER);\n");
        var crlf = new Migration(1, "init", "CREATE TABLE a (id INTEGER);\r\nCREATE TABLE b (id INTEGER);\r\n");

        Assert.Equal(lf.Checksum, crlf.Checksum);
        Assert.Matches("^[0-9a-f]{64}$", lf.Checksum);
    }

    [Fact]
    public async Task RunAsync_DatabaseVersionIsNewerThanKnown_ThrowsMigrationException()
    {
        using var context = new StorageTestContext();
        var runner = CreateRunner(context, new EmbeddedMigrationSource());
        await runner.RunAsync(Ct);
        await context.ExecuteAsync("INSERT INTO schema_migrations (version, name, checksum, applied_at) VALUES (99, 'future', 'x', 0)", Ct);

        var exception = await Assert.ThrowsAsync<MigrationException>(() => runner.RunAsync(Ct));

        Assert.Contains("newer", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_PendingMigrationOnExistingDatabase_BacksUpBeforeMigrating()
    {
        using var context = new StorageTestContext();
        await CreateRunner(context, new ListMigrationSource(InitMigration())).RunAsync(Ct);
        var v2 = new Migration(2, "add_t2", "CREATE TABLE t2 (id INTEGER);");

        var result = await CreateRunner(context, new ListMigrationSource(InitMigration(), v2)).RunAsync(Ct);

        Assert.Equal([2], result.Applied);
        Assert.Equal($"{context.Paths.DatabasePath}.bak-v1", result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal(1, await context.ScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE name = 't2'", Ct));
    }

    [Fact]
    public async Task RunAsync_MoreThanThreeBackups_KeepsOnlyNewestThree()
    {
        using var context = new StorageTestContext();
        var migrations = new List<Migration> { InitMigration() };
        await CreateRunner(context, new ListMigrationSource([.. migrations])).RunAsync(Ct);

        for (var version = 2; version <= 5; version++)
        {
            migrations.Add(new Migration(version, $"add_t{version}", $"CREATE TABLE t{version} (id INTEGER);"));
            await CreateRunner(context, new ListMigrationSource([.. migrations])).RunAsync(Ct);
        }

        var backups = Directory.GetFiles(Path.GetDirectoryName(context.Paths.DatabasePath)!, "bulwark.db.bak-v*")
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["bulwark.db.bak-v2", "bulwark.db.bak-v3", "bulwark.db.bak-v4"], backups);
    }

    [Fact]
    public async Task RunAsync_MigrationScriptFails_RollsBackThatMigration()
    {
        using var context = new StorageTestContext();
        await CreateRunner(context, new ListMigrationSource(InitMigration())).RunAsync(Ct);
        var broken = new Migration(2, "broken", "CREATE TABLE t2 (id INTEGER); THIS IS NOT SQL;");

        await Assert.ThrowsAsync<MigrationException>(
            () => CreateRunner(context, new ListMigrationSource(InitMigration(), broken)).RunAsync(Ct));

        Assert.Equal(1, await context.ScalarAsync<int>("SELECT MAX(version) FROM schema_migrations", Ct));
        Assert.Equal(0, await context.ScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE name = 't2'", Ct));
    }

    [Fact]
    public async Task RunAsync_RecordsChecksumAndAppliedTime()
    {
        using var context = new StorageTestContext();

        await CreateRunner(context, new EmbeddedMigrationSource()).RunAsync(Ct);

        Assert.Equal(InitMigration().Checksum, await context.ScalarAsync<string>("SELECT checksum FROM schema_migrations WHERE version = 1", Ct));
        Assert.Equal(context.Time.GetUtcNow().ToUnixTimeMilliseconds(), await context.ScalarAsync<long>("SELECT applied_at FROM schema_migrations WHERE version = 1", Ct));
    }
}
