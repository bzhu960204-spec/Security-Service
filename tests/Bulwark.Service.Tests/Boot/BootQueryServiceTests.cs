using Bulwark.Contracts;
using Bulwark.Core.Boot;
using Bulwark.Service.Boot;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Service.Tests.Boot;

public sealed class BootQueryServiceTests
{
    private static readonly BootRecord SampleBoot = new(
        new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
        35000,
        25000,
        10000,
        [new BootDegradation(BootDegradationKind.Driver, "slow.sys", "慢驱动", 4000, 3000)]);

    private readonly IBootPerformanceReader _reader = Substitute.For<IBootPerformanceReader>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BootQueryService CreateService() => new(_reader, _time, NullLogger<BootQueryService>.Instance);

    [Fact]
    public async Task GetAsync_WithinTenMinutes_UsesCacheThenReadsAgain()
    {
        _reader.ReadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([SampleBoot]);
        var service = CreateService();

        var first = await service.GetAsync(10, Ct);
        _time.Advance(BootQueryService.CacheDuration - TimeSpan.FromSeconds(1));
        var second = await service.GetAsync(10, Ct);

        Assert.Same(first, second);
        await _reader.Received(1).ReadAsync(10, Arg.Any<CancellationToken>());

        _time.Advance(TimeSpan.FromSeconds(1));
        await service.GetAsync(10, Ct);

        await _reader.Received(2).ReadAsync(10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_DifferentCounts_CachedSeparately()
    {
        _reader.ReadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([SampleBoot]);
        var service = CreateService();

        await service.GetAsync(5, Ct);
        await service.GetAsync(10, Ct);
        await service.GetAsync(5, Ct);

        await _reader.Received(1).ReadAsync(5, Arg.Any<CancellationToken>());
        await _reader.Received(1).ReadAsync(10, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_MapsRecordsToContract()
    {
        _reader.ReadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([SampleBoot]);

        var info = await CreateService().GetAsync(10, Ct);

        Assert.True(info.Available);
        Assert.Null(info.UnavailableReason);
        var boot = Assert.Single(info.Boots);
        Assert.Equal(35000, boot.BootTimeMs);
        Assert.Equal(25000, boot.MainPathBootTimeMs);
        Assert.Equal(10000, boot.PostBootTimeMs);
        var item = Assert.Single(boot.Degradations);
        Assert.Equal(BootDegradationKindValue.Driver, item.Kind);
        Assert.Equal("slow.sys", item.Name);
        Assert.Equal("慢驱动", item.FriendlyName);
        Assert.Equal(3000, item.DegradationTimeMs);
    }

    [Fact]
    public async Task GetAsync_Unavailable_ReturnsReasonWithoutThrowingAndDoesNotCache()
    {
        _reader.ReadAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BootPerformanceUnavailableException("需要管理员权限才能读取开机性能诊断日志。"));
        var service = CreateService();

        var info = await service.GetAsync(10, Ct);
        await service.GetAsync(10, Ct);

        Assert.False(info.Available);
        Assert.Equal("需要管理员权限才能读取开机性能诊断日志。", info.UnavailableReason);
        Assert.Empty(info.Boots);
        await _reader.Received(2).ReadAsync(10, Arg.Any<CancellationToken>());
    }
}
