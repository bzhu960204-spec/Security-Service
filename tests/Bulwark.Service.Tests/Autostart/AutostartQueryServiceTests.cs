using Bulwark.Core.Autostart;
using Bulwark.Service.Autostart;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

namespace Bulwark.Service.Tests.Autostart;

public sealed class AutostartQueryServiceTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));
    private readonly IAutostartCollector _collector = Substitute.For<IAutostartCollector>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AutostartQueryService Create() => new(_collector, _time, NullLogger<AutostartQueryService>.Instance);

    private AutostartSnapshot Snapshot() => new(_time.GetUtcNow(), [], []);

    [Fact]
    public async Task GetAsync_WithinThirtySeconds_CollectsOnce()
    {
        _collector.CollectAsync(Arg.Any<CancellationToken>()).Returns(_ => Snapshot());
        using var service = Create();

        var first = await service.GetAsync(Ct);
        _time.Advance(AutostartQueryService.CacheDuration - TimeSpan.FromSeconds(1));
        var second = await service.GetAsync(Ct);

        Assert.Same(first, second);
        await _collector.Received(1).CollectAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_AfterThirtySeconds_CollectsAgain()
    {
        _collector.CollectAsync(Arg.Any<CancellationToken>()).Returns(_ => Snapshot());
        using var service = Create();

        var first = await service.GetAsync(Ct);
        _time.Advance(AutostartQueryService.CacheDuration);
        var second = await service.GetAsync(Ct);

        Assert.NotSame(first, second);
        await _collector.Received(2).CollectAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_ConcurrentRequests_ShareOneCollection()
    {
        var pending = new TaskCompletionSource<AutostartSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        _collector.CollectAsync(Arg.Any<CancellationToken>()).Returns(pending.Task);
        using var service = Create();

        var first = service.GetAsync(Ct);
        var second = service.GetAsync(Ct);
        var snapshot = Snapshot();
        pending.SetResult(snapshot);

        Assert.Same(snapshot, await first);
        Assert.Same(snapshot, await second);
        await _collector.Received(1).CollectAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_CollectionFails_NextRequestCollectsAgain()
    {
        _collector.CollectAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<AutostartSnapshot>(new InvalidOperationException("boom")), _ => Task.FromResult(Snapshot()));
        using var service = Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetAsync(Ct));
        var snapshot = await service.GetAsync(Ct);

        Assert.NotNull(snapshot);
        await _collector.Received(2).CollectAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_CallerCancels_CollectionContinuesForOthers()
    {
        var pending = new TaskCompletionSource<AutostartSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        _collector.CollectAsync(Arg.Any<CancellationToken>()).Returns(pending.Task);
        using var service = Create();
        using var canceled = new CancellationTokenSource();

        var abandoned = service.GetAsync(canceled.Token);
        var waiting = service.GetAsync(Ct);
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);
        pending.SetResult(Snapshot());

        Assert.NotNull(await waiting);
        await _collector.Received(1).CollectAsync(Arg.Any<CancellationToken>());
    }
}
