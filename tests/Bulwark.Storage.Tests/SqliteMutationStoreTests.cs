using Bulwark.Core.Safety;
using Bulwark.Storage.Migrations;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Storage.Tests;

public sealed class SqliteMutationStoreTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<(StorageTestContext Context, SqliteMutationStore Store)> CreateAsync()
    {
        var context = new StorageTestContext();
        await new MigrationRunner(
            context.Factory, new EmbeddedMigrationSource(), context.Paths, context.Time, NullLogger<MigrationRunner>.Instance).RunAsync(Ct);
        return (context, new SqliteMutationStore(context.Factory));
    }

    private static MutationRecord Pending(StorageTestContext context, UndoRecord? undo = null) => new()
    {
        Feature = new FeatureId("autostart.guard"),
        Kind = MutationKind.Intercept,
        Subject = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Foo",
        Description = "删除启动项 Foo",
        Undo = undo,
        Status = MutationStatus.Pending,
        Trigger = "auto",
        CorrelationId = "c1",
        ActorSid = "S-1-5-18",
        CreatedAt = context.Time.GetUtcNow(),
    };

    private static async Task<MutationRecord> LoadAsync(SqliteMutationStore store, long id)
    {
        var record = await store.GetAsync(id, Ct);
        Assert.NotNull(record);
        return record;
    }

    [Fact]
    public async Task MarkUnknownAsync_PendingRecord_BecomesUnknownAndRevertible()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var id = await store.InsertPendingAsync(Pending(context, new UndoRecord("registry.value", "{}")), Ct);

        await store.MarkUnknownAsync(id, Ct);

        Assert.Equal(MutationStatus.Unknown, (await LoadAsync(store, id)).Status);
        Assert.Equal(id, Assert.Single(await store.GetRevertibleAsync(Ct)).Id);
    }

    [Fact]
    public async Task MarkUnknownAsync_MissingRecord_Throws()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.MarkUnknownAsync(42, Ct));
    }

    [Fact]
    public async Task QueryAsync_BeforeIdAndLimit_PagesNewestFirst()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var ids = new List<long>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await store.InsertPendingAsync(Pending(context), Ct));
        }

        var page1 = await store.QueryAsync(null, 2, Ct);
        var page2 = await store.QueryAsync(page1[^1].Id, 2, Ct);
        var page3 = await store.QueryAsync(page2[^1].Id, 2, Ct);

        Assert.Equal([ids[4], ids[3]], page1.Select(r => r.Id));
        Assert.Equal([ids[2], ids[1]], page2.Select(r => r.Id));
        Assert.Equal([ids[0]], page3.Select(r => r.Id));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task QueryAsync_LimitBelowOne_Throws(int limit)
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.QueryAsync(null, limit, Ct));
    }

    [Fact]
    public async Task InsertPendingAsync_ThenGet_RoundTripsAllFields()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var record = Pending(context, new UndoRecord("registry.value", "{\"v\":1}"));

        var id = await store.InsertPendingAsync(record, Ct);
        var loaded = await store.GetAsync(id, Ct);

        Assert.NotNull(loaded);
        Assert.Equal(record with { Id = id }, loaded);
    }

    [Fact]
    public async Task InsertPendingAsync_NonPendingStatus_Throws()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.InsertPendingAsync(Pending(context) with { Status = MutationStatus.Applied }, Ct));
    }

    [Fact]
    public async Task MarkMethods_UpdateStatusAndTimes()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var applied = await store.InsertPendingAsync(Pending(context), Ct);
        var failed = await store.InsertPendingAsync(Pending(context), Ct);
        var reverted = await store.InsertPendingAsync(Pending(context), Ct);
        var revertFailed = await store.InsertPendingAsync(Pending(context), Ct);
        var at = context.Time.GetUtcNow().AddMinutes(1);

        await store.MarkAppliedAsync(applied, at, Ct);
        await store.MarkFailedAsync(failed, "boom", Ct);
        await store.MarkRevertedAsync(reverted, at, Ct);
        await store.MarkRevertFailedAsync(revertFailed, "nope", Ct);

        var a = await LoadAsync(store, applied);
        Assert.Equal(MutationStatus.Applied, a.Status);
        Assert.Equal(at, a.AppliedAt);
        var f = await LoadAsync(store, failed);
        Assert.Equal(MutationStatus.Failed, f.Status);
        Assert.Equal("boom", f.Error);
        var r = await LoadAsync(store, reverted);
        Assert.Equal(MutationStatus.Reverted, r.Status);
        Assert.Equal(at, r.RevertedAt);
        var rf = await LoadAsync(store, revertFailed);
        Assert.Equal(MutationStatus.RevertFailed, rf.Status);
        Assert.Equal("nope", rf.Error);
    }

    [Fact]
    public async Task MarkAppliedAsync_MissingRecord_Throws()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.MarkAppliedAsync(999, context.Time.GetUtcNow(), Ct));
    }

    [Fact]
    public async Task GetAsync_MissingRecord_ReturnsNull()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;

        Assert.Null(await store.GetAsync(42, Ct));
    }

    [Fact]
    public async Task GetRevertibleAsync_OnlyAppliedOrUnknownWithUndo_NewestFirst()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var undo = new UndoRecord("registry.value", "{}");
        var older = await store.InsertPendingAsync(Pending(context, undo), Ct);
        await store.MarkAppliedAsync(older, context.Time.GetUtcNow(), Ct);
        var noUndo = await store.InsertPendingAsync(Pending(context), Ct);
        await store.MarkAppliedAsync(noUndo, context.Time.GetUtcNow(), Ct);
        var failed = await store.InsertPendingAsync(Pending(context, undo), Ct);
        await store.MarkFailedAsync(failed, "x", Ct);
        var reverted = await store.InsertPendingAsync(Pending(context, undo), Ct);
        await store.MarkRevertedAsync(reverted, context.Time.GetUtcNow(), Ct);
        var unknown = await store.InsertPendingAsync(Pending(context, undo), Ct);
        await store.MarkPendingAsUnknownAsync(Ct);
        var newer = await store.InsertPendingAsync(Pending(context, undo), Ct);
        await store.MarkAppliedAsync(newer, context.Time.GetUtcNow(), Ct);

        var revertible = await store.GetRevertibleAsync(Ct);

        Assert.Equal([newer, unknown, older], revertible.Select(r => r.Id));
    }

    [Fact]
    public async Task MarkPendingAsUnknownAsync_OnlyChangesPendingAndReturnsCount()
    {
        var (context, store) = await CreateAsync();
        using var _ = context;
        var p1 = await store.InsertPendingAsync(Pending(context), Ct);
        var p2 = await store.InsertPendingAsync(Pending(context), Ct);
        var applied = await store.InsertPendingAsync(Pending(context), Ct);
        await store.MarkAppliedAsync(applied, context.Time.GetUtcNow(), Ct);

        var count = await store.MarkPendingAsUnknownAsync(Ct);

        Assert.Equal(2, count);
        Assert.Equal(MutationStatus.Unknown, (await LoadAsync(store, p1)).Status);
        Assert.Equal(MutationStatus.Unknown, (await LoadAsync(store, p2)).Status);
        Assert.Equal(MutationStatus.Applied, (await LoadAsync(store, applied)).Status);
        Assert.Equal(0, await store.MarkPendingAsUnknownAsync(Ct));
    }
}
