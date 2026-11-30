using Bulwark.Core.Events;
using Bulwark.Core.Safety;
using Bulwark.Storage.Migrations;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Storage.Tests;

public sealed class SqliteEventStoreTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset BaseTime = new(2026, 11, 4, 8, 0, 0, TimeSpan.Zero);

    private static async Task<(StorageTestContext Context, SqliteEventStore Store)> CreateAsync()
    {
        var context = new StorageTestContext();
        await new MigrationRunner(
            context.Factory, new EmbeddedMigrationSource(), context.Paths, context.Time, NullLogger<MigrationRunner>.Instance).RunAsync(Ct);
        return (context, new SqliteEventStore(context.Factory));
    }

    private static SecurityEvent Event(int minuteOffset = 0, string category = EventCategories.System, EventSeverity severity = EventSeverity.Info) => new()
    {
        OccurredAt = BaseTime.AddMinutes(minuteOffset),
        Category = category,
        Kind = EventKinds.ServiceStarted,
        Severity = severity,
        Outcome = EventOutcome.Observed,
        Summary = $"事件 {minuteOffset}",
    };

    [Fact]
    public async Task AppendAsync_AllFields_RoundTrip()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var original = new SecurityEvent
        {
            OccurredAt = new DateTimeOffset(2026, 11, 4, 8, 30, 15, 123, TimeSpan.Zero),
            Category = EventCategories.Mutation,
            Kind = "autostart.removed",
            Severity = EventSeverity.Warning,
            Feature = new FeatureId("autostart.guard"),
            EffectiveMode = FeatureMode.Enforce,
            Outcome = EventOutcome.Blocked,
            Subject = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Foo",
            Summary = "已阻止启动项",
            DataJson = """{"path":"C:\\foo.exe"}""",
            CorrelationId = "corr-1",
            ActorSid = "S-1-5-21-1",
        };

        await store.AppendAsync([original], Ct);
        var loaded = Assert.Single(await store.QueryAsync(new EventQuery(), Ct));

        Assert.Equal(original with { Id = loaded.Id }, loaded);
        Assert.True(loaded.Id > 0);
        Assert.Equal(TimeSpan.Zero, loaded.OccurredAt.Offset);
        Assert.Equal(123, loaded.OccurredAt.Millisecond);
    }

    [Fact]
    public async Task AppendAsync_NonUtcTimestamp_ReturnsEquivalentUtcInstant()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var local = new DateTimeOffset(2026, 11, 4, 16, 0, 0, 500, TimeSpan.FromHours(8));

        await store.AppendAsync([Event() with { OccurredAt = local }], Ct);
        var loaded = Assert.Single(await store.QueryAsync(new EventQuery(), Ct));

        Assert.Equal(local, loaded.OccurredAt);
        Assert.Equal(TimeSpan.Zero, loaded.OccurredAt.Offset);
    }

    [Fact]
    public async Task AppendAsync_EmptyList_DoesNothing()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await store.AppendAsync([], Ct);

        Assert.Empty(await store.QueryAsync(new EventQuery(), Ct));
    }

    [Fact]
    public async Task AppendAsync_Batch_WritesAllInOneCall()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await store.AppendAsync([Event(1), Event(2), Event(3)], Ct);

        var loaded = await store.QueryAsync(new EventQuery(), Ct);
        Assert.Equal(["事件 3", "事件 2", "事件 1"], loaded.Select(e => e.Summary));
    }

    [Fact]
    public async Task QueryAsync_FromAndTo_FilterInclusively()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([Event(0), Event(10), Event(20), Event(30)], Ct);

        var from = await store.QueryAsync(new EventQuery { From = BaseTime.AddMinutes(10) }, Ct);
        var to = await store.QueryAsync(new EventQuery { To = BaseTime.AddMinutes(20) }, Ct);

        Assert.Equal(["事件 30", "事件 20", "事件 10"], from.Select(e => e.Summary));
        Assert.Equal(["事件 20", "事件 10", "事件 0"], to.Select(e => e.Summary));
    }

    [Fact]
    public async Task QueryAsync_Category_FiltersByCategory()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([Event(1, EventCategories.System), Event(2, EventCategories.Audit), Event(3, EventCategories.System)], Ct);

        var loaded = await store.QueryAsync(new EventQuery { Category = EventCategories.Audit }, Ct);

        Assert.Equal(["事件 2"], loaded.Select(e => e.Summary));
    }

    [Fact]
    public async Task QueryAsync_MinSeverity_ReturnsEqualOrHigher()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync(
            [Event(1, severity: EventSeverity.Info), Event(2, severity: EventSeverity.Warning), Event(3, severity: EventSeverity.Critical)], Ct);

        var loaded = await store.QueryAsync(new EventQuery { MinSeverity = EventSeverity.Warning }, Ct);

        Assert.Equal(["事件 3", "事件 2"], loaded.Select(e => e.Summary));
    }

    [Fact]
    public async Task QueryAsync_BeforeIdAndLimit_PagesNewestFirst()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([.. Enumerable.Range(1, 5).Select(i => Event(i))], Ct);

        var page1 = await store.QueryAsync(new EventQuery { Limit = 2 }, Ct);
        var page2 = await store.QueryAsync(new EventQuery { Limit = 2, BeforeId = page1[^1].Id }, Ct);
        var page3 = await store.QueryAsync(new EventQuery { Limit = 2, BeforeId = page2[^1].Id }, Ct);

        Assert.Equal(["事件 5", "事件 4"], page1.Select(e => e.Summary));
        Assert.Equal(["事件 3", "事件 2"], page2.Select(e => e.Summary));
        Assert.Equal(["事件 1"], page3.Select(e => e.Summary));
    }

    [Fact]
    public async Task QueryAsync_LimitAboveMaximum_IsCappedAt1000()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([.. Enumerable.Range(0, 1005).Select(i => Event(i))], Ct);

        var loaded = await store.QueryAsync(new EventQuery { Limit = 5000 }, Ct);

        Assert.Equal(1000, loaded.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task QueryAsync_LimitBelowOne_Throws(int limit)
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.QueryAsync(new EventQuery { Limit = limit }, Ct));
    }

    [Fact]
    public async Task QueryAsync_CategoryLooksLikeSql_IsTreatedAsData()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([Event(1)], Ct);

        var loaded = await store.QueryAsync(new EventQuery { Category = "system' OR '1'='1" }, Ct);

        Assert.Empty(loaded);
    }

    [Fact]
    public async Task CountAsync_From_CountsInclusiveByCategoryAndSeverity()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync(
        [
            Event(0, EventCategories.Audit, EventSeverity.Critical),
            Event(10, EventCategories.Audit, EventSeverity.Info),
            Event(20, EventCategories.System, EventSeverity.Warning),
            Event(30, EventCategories.System, EventSeverity.Info),
        ], Ct);

        var counts = await store.CountAsync(BaseTime.AddMinutes(10), Ct);

        Assert.Equal(3, counts.Total);
        Assert.Equal(1, counts.ByCategory[EventCategories.Audit]);
        Assert.Equal(2, counts.ByCategory[EventCategories.System]);
        Assert.Equal(2, counts.BySeverity[EventSeverity.Info]);
        Assert.Equal(1, counts.BySeverity[EventSeverity.Warning]);
        Assert.False(counts.BySeverity.ContainsKey(EventSeverity.Critical));
    }

    [Fact]
    public async Task CountAsync_NoEvents_ReturnsZero()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        var counts = await store.CountAsync(BaseTime, Ct);

        Assert.Equal(0, counts.Total);
        Assert.Empty(counts.ByCategory);
        Assert.Empty(counts.BySeverity);
    }

    [Fact]
    public async Task PruneAsync_OlderThan_DeletesOldEventsExceptKeptCategories()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync(
        [
            Event(0, EventCategories.System),
            Event(1, EventCategories.Audit),
            Event(2, EventCategories.Mutation),
            Event(10, EventCategories.System),
        ], Ct);

        var deleted = await store.PruneAsync(BaseTime.AddMinutes(10), long.MaxValue, [EventCategories.Audit], Ct);

        Assert.Equal(2, deleted);
        var remaining = await store.QueryAsync(new EventQuery(), Ct);
        Assert.Equal(["事件 10", "事件 1"], remaining.Select(e => e.Summary));
    }

    [Fact]
    public async Task PruneAsync_MaxRows_DeletesOldestNonKeptEventsOnly()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync(
        [
            Event(1, EventCategories.Audit),
            Event(2, EventCategories.System),
            Event(3, EventCategories.Audit),
            Event(4, EventCategories.System),
            Event(5, EventCategories.System),
            Event(6, EventCategories.System),
        ], Ct);

        var deleted = await store.PruneAsync(BaseTime.AddMinutes(-1), 2, [EventCategories.Audit], Ct);

        Assert.Equal(2, deleted);
        var remaining = await store.QueryAsync(new EventQuery(), Ct);
        Assert.Equal(["事件 6", "事件 5", "事件 3", "事件 1"], remaining.Select(e => e.Summary));
    }

    [Fact]
    public async Task PruneAsync_NoKeptCategories_DeletesAllOldEvents()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([Event(0, EventCategories.Audit), Event(1, EventCategories.System), Event(5)], Ct);

        var deleted = await store.PruneAsync(BaseTime.AddMinutes(5), long.MaxValue, [], Ct);

        Assert.Equal(2, deleted);
        Assert.Equal(["事件 5"], (await store.QueryAsync(new EventQuery(), Ct)).Select(e => e.Summary));
    }

    [Fact]
    public async Task PruneAsync_MoreThanOneBatch_DeletesEverythingInBatches()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([.. Enumerable.Range(0, 12_001).Select(i => Event(0))], Ct);
        await store.AppendAsync([Event(10)], Ct);

        var deleted = await store.PruneAsync(BaseTime.AddMinutes(1), long.MaxValue, [EventCategories.Audit], Ct);

        Assert.Equal(12_001, deleted);
        Assert.Equal(["事件 10"], (await store.QueryAsync(new EventQuery(), Ct)).Select(e => e.Summary));
    }

    [Fact]
    public async Task PruneAsync_MaxRowsAcrossBatches_KeepsNewestMaxRows()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([.. Enumerable.Range(0, 7_000).Select(i => Event(i))], Ct);

        var deleted = await store.PruneAsync(BaseTime.AddMinutes(-1), 1_000, [], Ct);

        Assert.Equal(6_000, deleted);
        var remaining = await store.QueryAsync(new EventQuery { Limit = 1000 }, Ct);
        Assert.Equal(1_000, remaining.Count);
        Assert.Equal("事件 6999", remaining[0].Summary);
        Assert.Equal("事件 6000", remaining[^1].Summary);
    }

    [Fact]
    public async Task PruneAsync_KeepCategoryLooksLikeSql_IsTreatedAsData()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync([Event(0, EventCategories.System)], Ct);

        var deleted = await store.PruneAsync(BaseTime.AddMinutes(1), long.MaxValue, ["x') OR 1=1 --"], Ct);

        Assert.Equal(1, deleted);
    }

    [Fact]
    public async Task PruneCategoryAsync_DeletesOnlyThatCategoryBeforeCutoff()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        await store.AppendAsync(
        [
            Event(0, EventCategories.Audit),
            Event(1, EventCategories.System),
            Event(10, EventCategories.Audit),
        ], Ct);

        var deleted = await store.PruneCategoryAsync(EventCategories.Audit, BaseTime.AddMinutes(10), Ct);

        Assert.Equal(1, deleted);
        Assert.Equal(["事件 10", "事件 1"], (await store.QueryAsync(new EventQuery(), Ct)).Select(e => e.Summary));
    }
}
