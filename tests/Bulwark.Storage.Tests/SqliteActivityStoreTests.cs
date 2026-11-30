using Bulwark.Core.Activity;
using Bulwark.Storage.Migrations;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Storage.Tests;

public sealed class SqliteActivityStoreTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Base = new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);

    private static async Task<(StorageTestContext Context, SqliteActivityStore Store)> CreateAsync()
    {
        var context = new StorageTestContext();
        await new MigrationRunner(
            context.Factory, new EmbeddedMigrationSource(), context.Paths, context.Time, NullLogger<MigrationRunner>.Instance).RunAsync(Ct);
        return (context, new SqliteActivityStore(context.Factory, context.Time));
    }

    internal static ProcessActivity Process(long recordId, string image = @"C:\Windows\System32\notepad.exe", DateTimeOffset? at = null) => new()
    {
        RecordId = recordId,
        OccurredAt = at ?? Base.AddSeconds(recordId),
        ProcessGuid = "{2c8a5b4e-1234-6123-0b00-000000000f00}",
        ProcessId = 4321,
        Image = image,
        CommandLine = "notepad.exe secret.txt",
        CurrentDirectory = @"C:\Users\bob\",
        UserName = @"PC\bob",
        IntegrityLevel = "Medium",
        Hashes = "SHA256=ABCDEF",
        Company = "Microsoft Corporation",
        Description = "Notepad",
        ParentProcessGuid = "{2c8a5b4e-1234-6123-0a00-000000000f00}",
        ParentImage = @"C:\Windows\explorer.exe",
    };

    internal static NetworkActivity Connection(long recordId, string image = @"C:\Program Files\Browser\browser.exe", DateTimeOffset? at = null) => new()
    {
        RecordId = recordId,
        OccurredAt = at ?? Base.AddSeconds(recordId),
        ProcessGuid = "{2c8a5b4e-1234-6123-0b00-000000000f00}",
        ProcessId = 4321,
        Image = image,
        UserName = @"PC\bob",
        Protocol = "tcp",
        Initiated = true,
        SourceIp = "192.168.1.10",
        SourcePort = 50123,
        DestinationIp = "203.0.113.5",
        DestinationHostname = null,
        DestinationPort = 443,
    };

    private static ActivityFilter All(int limit = 100) => new(null, null, null, null, limit);

    [Fact]
    public async Task AppendAsync_Records_RoundTripAllFieldsAndLastRecordId()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var process = Process(10);
        var connection = Connection(11);

        await store.AppendAsync([process], [connection], 11, Ct);

        var processes = await store.QueryProcessesAsync(All(), Ct);
        var connections = await store.QueryConnectionsAsync(All(), Ct);
        Assert.Equal(process with { Id = processes.Single().Id }, processes.Single());
        Assert.Equal(connection with { Id = connections.Single().Id }, connections.Single());
        Assert.Equal(11, await store.GetLastRecordIdAsync(Ct));
    }

    [Fact]
    public async Task GetLastRecordIdAsync_NeverWritten_ReturnsNull()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        Assert.Null(await store.GetLastRecordIdAsync(Ct));
    }

    [Fact]
    public async Task AppendAsync_EmptyBatch_UpdatesLastRecordIdReadableThroughSettingsStore()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var settings = new SqliteSettingsStore(context.Factory, context.Time);

        await store.AppendAsync([], [], 500, Ct);
        context.Time.Advance(TimeSpan.FromMinutes(1));
        await store.AppendAsync([], [], 600, Ct);

        Assert.Equal(600, await settings.GetAsync<long>(SqliteActivityStore.LastRecordIdKey, Ct));
        Assert.Equal(600, await store.GetLastRecordIdAsync(Ct));
        Assert.Equal(context.Time.GetUtcNow().ToUnixTimeMilliseconds(), await context.ScalarAsync<long>(
            "SELECT updated_at FROM settings WHERE key = 'activity.sysmon.last_record_id'", Ct));
        Assert.Equal(0, await context.ScalarAsync<int>("SELECT COUNT(*) FROM process_activity", Ct));
    }

    [Fact]
    public async Task AppendAsync_SecondTableInsertFails_RollsBackRecordsAndLastRecordId()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([Process(1)], [], 1, Ct);
        await context.ExecuteAsync(
            "CREATE TRIGGER fail_network BEFORE INSERT ON network_activity BEGIN SELECT RAISE(ABORT, 'simulated failure'); END;", Ct);

        await Assert.ThrowsAsync<SqliteException>(() => store.AppendAsync([Process(2), Process(3)], [Connection(4)], 4, Ct));

        Assert.Equal(1, await context.ScalarAsync<int>("SELECT COUNT(*) FROM process_activity", Ct));
        Assert.Equal(0, await context.ScalarAsync<int>("SELECT COUNT(*) FROM network_activity", Ct));
        Assert.Equal(1, await store.GetLastRecordIdAsync(Ct));
    }

    [Fact]
    public async Task QueryProcessesAsync_BeforeIdAndLimit_PagesByIdDescending()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([.. Enumerable.Range(1, 5).Select(i => Process(i))], [], 5, Ct);

        var first = await store.QueryProcessesAsync(All(limit: 2), Ct);
        var second = await store.QueryProcessesAsync(new ActivityFilter(null, null, null, first[^1].Id, 2), Ct);

        Assert.Equal([5L, 4L], first.Select(p => p.RecordId));
        Assert.Equal([3L, 2L], second.Select(p => p.RecordId));
    }

    [Fact]
    public async Task QueryConnectionsAsync_TimeRange_ReturnsOnlyRecordsInRange()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([], [.. Enumerable.Range(1, 5).Select(i => Connection(i))], 5, Ct);

        var result = await store.QueryConnectionsAsync(new ActivityFilter(Base.AddSeconds(2), Base.AddSeconds(4), null, null, 100), Ct);

        Assert.Equal([4L, 3L, 2L], result.Select(c => c.RecordId));
    }

    [Theory]
    [InlineData("100%", "100%")]
    [InlineData("a_b", "a_b")]
    [InlineData(@"dir\sub", @"dir\sub")]
    public async Task QueryProcessesAsync_ImageContainsSpecialCharacters_MatchesLiterally(string search, string expectedFragment)
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync(
        [
            Process(1, @"C:\app\100%.exe"),
            Process(2, @"C:\app\1000.exe"),
            Process(3, @"C:\app\a_b.exe"),
            Process(4, @"C:\app\axb.exe"),
            Process(5, @"C:\dir\sub\x.exe"),
            Process(6, @"C:\dirxsub\x.exe"),
        ], [], 6, Ct);

        var result = await store.QueryProcessesAsync(new ActivityFilter(null, null, search, null, 100), Ct);

        var single = Assert.Single(result);
        Assert.Contains(expectedFragment, single.Image, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryConnectionsAsync_ImageContains_IsCaseInsensitive()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([], [Connection(1, @"C:\Apps\Browser.exe"), Connection(2, @"C:\Apps\other.exe")], 2, Ct);

        var result = await store.QueryConnectionsAsync(new ActivityFilter(null, null, "BROWSER", null, 100), Ct);

        Assert.Equal(@"C:\Apps\Browser.exe", Assert.Single(result).Image);
    }

    [Theory]
    [InlineData("abc", "%abc%")]
    [InlineData("50%", @"%50\%%")]
    [InlineData("a_b", @"%a\_b%")]
    [InlineData(@"C:\x", @"%C:\\x%")]
    public void ToContainsPattern_SpecialCharacters_AreEscaped(string value, string expected) =>
        Assert.Equal(expected, SqliteActivityStore.ToContainsPattern(value));
}
