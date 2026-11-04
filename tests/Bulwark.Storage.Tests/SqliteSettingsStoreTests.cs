using Bulwark.Core.Safety;
using Bulwark.Storage.Migrations;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Storage.Tests;

public sealed class SqliteSettingsStoreTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private sealed record Sample(string Name, FeatureMode Mode, IReadOnlyList<int> Values);

    private static async Task<(StorageTestContext Context, SqliteSettingsStore Store)> CreateAsync()
    {
        var context = new StorageTestContext();
        await new MigrationRunner(
            context.Factory, new EmbeddedMigrationSource(), context.Paths, context.Time, NullLogger<MigrationRunner>.Instance).RunAsync(Ct);
        return (context, new SqliteSettingsStore(context.Factory, context.Time));
    }

    [Fact]
    public async Task SetAsync_ComplexObjectWithEnum_RoundTripsAsCamelCaseJson()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var value = new Sample("守卫", FeatureMode.Enforce, [1, 2, 3]);

        await store.SetAsync("feature.autostart.guard.mode", value, null, Ct);
        var loaded = await store.GetAsync<Sample>("feature.autostart.guard.mode", Ct);

        Assert.NotNull(loaded);
        Assert.Equal(value.Name, loaded.Name);
        Assert.Equal(value.Mode, loaded.Mode);
        Assert.Equal(value.Values, loaded.Values);
        var json = await context.ScalarAsync<string>("SELECT value_json FROM settings WHERE key = 'feature.autostart.guard.mode'", Ct);
        Assert.Contains("\"mode\":\"Enforce\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAsync_MissingKey_ReturnsDefault()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        Assert.Null(await store.GetAsync<string>("missing.key", Ct));
        Assert.Equal(0, await store.GetAsync<int>("missing.key", Ct));
    }

    [Fact]
    public async Task SetAsync_ExistingKey_OverwritesValueAndRecordsUpdater()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.SetAsync("storage.events.retention_days", 90, null, Ct);
        context.Time.Advance(TimeSpan.FromMinutes(5));

        await store.SetAsync("storage.events.retention_days", 30, "S-1-5-21-1", Ct);

        Assert.Equal(30, await store.GetAsync<int>("storage.events.retention_days", Ct));
        Assert.Equal("S-1-5-21-1", await context.ScalarAsync<string>("SELECT updated_by FROM settings WHERE key = 'storage.events.retention_days'", Ct));
        Assert.Equal(
            context.Time.GetUtcNow().ToUnixTimeMilliseconds(),
            await context.ScalarAsync<long>("SELECT updated_at FROM settings WHERE key = 'storage.events.retention_days'", Ct));
        Assert.Equal(1, await context.ScalarAsync<int>("SELECT COUNT(*) FROM settings", Ct));
    }

    [Fact]
    public async Task SetAsync_SystemWrite_StoresNullUpdatedBy()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await store.SetAsync("a.b", true, null, Ct);

        Assert.Null(await context.ScalarAsync<string>("SELECT updated_by FROM settings WHERE key = 'a.b'", Ct));
    }

    [Fact]
    public async Task RemoveAsync_ExistingAndMissingKeys_ReportsWhetherDeleted()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.SetAsync("a.b", 1, null, Ct);

        Assert.True(await store.RemoveAsync("a.b", Ct));
        Assert.False(await store.RemoveAsync("a.b", Ct));
        Assert.Equal(0, await store.GetAsync<int>("a.b", Ct));
    }

    [Theory]
    [InlineData("Feature.Mode")]
    [InlineData("has space")]
    [InlineData("")]
    [InlineData("ends.with.")]
    public async Task Operations_InvalidKey_ThrowArgumentException(string key)
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.GetAsync<int>(key, Ct));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.SetAsync(key, 1, null, Ct));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.RemoveAsync(key, Ct));
    }
}
