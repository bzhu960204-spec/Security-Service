using Bulwark.Core.Settings;
using Bulwark.Storage.Migrations;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Storage.Tests;

public sealed class ActivityRetentionTaskTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<(StorageTestContext Context, SqliteActivityStore Store, SqliteSettingsStore Settings)> CreateAsync()
    {
        var context = new StorageTestContext();
        await new MigrationRunner(
            context.Factory, new EmbeddedMigrationSource(), context.Paths, context.Time, NullLogger<MigrationRunner>.Instance).RunAsync(Ct);
        return (context, new SqliteActivityStore(context.Factory, context.Time), new SqliteSettingsStore(context.Factory, context.Time));
    }

    private static ActivityRetentionTask CreateTask(StorageTestContext context, ISettingsStore settings) =>
        new(context.Factory, settings, NullLogger<ActivityRetentionTask>.Instance);

    [Fact]
    public async Task PruneAsync_DefaultRetention_DeletesRecordsOlderThan30DaysFromBothTables()
    {
        var (context, store, settings) = await CreateAsync();
        using var _ = context;
        var now = context.Time.GetUtcNow();
        await store.AppendAsync(
            [SqliteActivityStoreTests.Process(1, at: now.AddDays(-31)), SqliteActivityStoreTests.Process(2, at: now.AddDays(-29))],
            [SqliteActivityStoreTests.Connection(3, at: now.AddDays(-40)), SqliteActivityStoreTests.Connection(4, at: now.AddDays(-1))],
            4,
            Ct);

        var deleted = await CreateTask(context, settings).PruneAsync(now, Ct);

        Assert.Equal(2, deleted);
        Assert.Equal(2, await context.ScalarAsync<long>("SELECT record_id FROM process_activity", Ct));
        Assert.Equal(4, await context.ScalarAsync<long>("SELECT record_id FROM network_activity", Ct));
    }

    [Fact]
    public async Task PruneAsync_MoreRowsThanMaxRows_DeletesOldestPerTable()
    {
        var (context, store, settings) = await CreateAsync();
        using var _ = context;
        var now = context.Time.GetUtcNow();
        await settings.SetAsync(ActivityRetentionTask.MaxRowsKey, 2L, null, Ct);
        await store.AppendAsync(
            [.. Enumerable.Range(1, 5).Select(i => SqliteActivityStoreTests.Process(i, at: now))],
            [.. Enumerable.Range(6, 3).Select(i => SqliteActivityStoreTests.Connection(i, at: now))],
            8,
            Ct);

        var deleted = await CreateTask(context, settings).PruneAsync(now, Ct);

        Assert.Equal(4, deleted);
        Assert.Equal(9, await context.ScalarAsync<long>("SELECT SUM(record_id) FROM process_activity", Ct));
        Assert.Equal(15, await context.ScalarAsync<long>("SELECT SUM(record_id) FROM network_activity", Ct));
    }

    [Fact]
    public async Task PruneAsync_MoreThanOneBatch_DeletesAll()
    {
        var (context, store, settings) = await CreateAsync();
        using var _ = context;
        var now = context.Time.GetUtcNow();
        var count = (int)ActivityRetentionTask.BatchSize + 10;
        await store.AppendAsync([.. Enumerable.Range(1, count).Select(i => SqliteActivityStoreTests.Process(i, at: now.AddDays(-60)))], [], count, Ct);

        var deleted = await CreateTask(context, settings).PruneAsync(now, Ct);

        Assert.Equal(count, deleted);
        Assert.Equal(0, await context.ScalarAsync<long>("SELECT COUNT(*) FROM process_activity", Ct));
    }

    [Fact]
    public async Task PruneAsync_RetentionDaysSetting_IsUsed()
    {
        var (context, store, settings) = await CreateAsync();
        using var _ = context;
        var now = context.Time.GetUtcNow();
        await settings.SetAsync(ActivityRetentionTask.RetentionDaysKey, 7L, null, Ct);
        await store.AppendAsync([SqliteActivityStoreTests.Process(1, at: now.AddDays(-8)), SqliteActivityStoreTests.Process(2, at: now.AddDays(-6))], [], 2, Ct);

        Assert.Equal(1, await CreateTask(context, settings).PruneAsync(now, Ct));
    }

    [Fact]
    public async Task PruneAsync_InvalidOrUnreadableSettings_UsesDefaults()
    {
        var (context, store, _) = await CreateAsync();
        using var __ = context;
        var now = context.Time.GetUtcNow();
        var settings = Substitute.For<ISettingsStore>();
        settings.GetAsync<long?>(ActivityRetentionTask.RetentionDaysKey, Arg.Any<CancellationToken>()).Returns(0L);
        settings.GetAsync<long?>(ActivityRetentionTask.MaxRowsKey, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("broken"));
        await store.AppendAsync([SqliteActivityStoreTests.Process(1, at: now.AddDays(-31)), SqliteActivityStoreTests.Process(2, at: now.AddDays(-1))], [], 2, Ct);

        Assert.Equal(1, await CreateTask(context, settings).PruneAsync(now, Ct));
        Assert.Equal(1, await context.ScalarAsync<long>("SELECT COUNT(*) FROM process_activity", Ct));
    }
}
