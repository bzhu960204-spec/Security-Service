using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core.Features;
using Bulwark.Core.Safety;
using Bulwark.Ipc;
using Bulwark.Service.Features;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Tests.Ipc;

/// <summary>新的 IUserApi 方法：通过真实管道往返，参数在服务端校验（T1.18 §6）。</summary>
public sealed class UserApiQueryTests
{
    private static readonly FeatureDescriptor TestFeature = new(new FeatureId("test.feature"), "测试功能", "用于测试的功能");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<IpcTestServer> StartAsync() =>
        IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddFeatureDescriptor(TestFeature);
        });

    [Fact]
    public async Task GetFeatures_RegisteredFeature_RoundTripsWithModes()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var features = await connection.User.GetFeaturesAsync(Ct);

        var feature = Assert.Single(features, f => f.Id == "test.feature");
        Assert.Equal("test.feature", feature.Id);
        Assert.Equal("测试功能", feature.DisplayName);
        Assert.Equal("用于测试的功能", feature.Description);
        Assert.Equal(Contracts.FeatureMode.Audit, feature.ConfiguredMode);
        Assert.Equal(Contracts.FeatureMode.Audit, feature.EffectiveMode);
        Assert.False(feature.HasRunner);
        Assert.Equal(Contracts.FeatureState.Running, feature.State);
    }

    [Fact]
    public async Task QueryEvents_Default_ReturnsEventsWithoutDataJsonOrActorSid()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var page = await connection.User.QueryEventsAsync(new EventQueryRequest(), Ct);

        Assert.NotEmpty(page.Items);
        Assert.Contains(page.Items, e => e.Kind == "safety.ceiling");
        var json = JsonSerializer.Serialize(page, BulwarkJson.Options);
        Assert.DoesNotContain("dataJson", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("actorSid", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task QueryEvents_LimitOne_ReturnsNextBeforeIdWhenMoreExist()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);
        var all = await connection.User.QueryEventsAsync(new EventQueryRequest(), Ct);
        Assert.True(all.Items.Count >= 2);

        var first = await connection.User.QueryEventsAsync(new EventQueryRequest { Limit = 1 }, Ct);
        var second = await connection.User.QueryEventsAsync(new EventQueryRequest { Limit = 1, BeforeId = first.NextBeforeId }, Ct);

        Assert.Equal(all.Items[0].Id, Assert.Single(first.Items).Id);
        Assert.Equal(first.Items[0].Id, first.NextBeforeId);
        Assert.Equal(all.Items[1].Id, Assert.Single(second.Items).Id);
        Assert.Null(all.NextBeforeId);
    }

    public static TheoryData<EventQueryRequest> InvalidEventQueries => new()
    {
        new EventQueryRequest { Limit = 0 },
        new EventQueryRequest { Limit = EventQueryRequest.MaxLimit + 1 },
        new EventQueryRequest { Category = "unknown" },
        new EventQueryRequest { Category = "AUDIT" },
        new EventQueryRequest { BeforeId = 0 },
        new EventQueryRequest { MinSeverity = (EventSeverityLevel)99 },
        new EventQueryRequest
        {
            From = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero),
            To = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        },
    };

    [Theory]
    [MemberData(nameof(InvalidEventQueries))]
    public async Task QueryEvents_InvalidRequest_InvalidArgument(EventQueryRequest request)
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => connection.User.QueryEventsAsync(request, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.Code);
    }

    [Fact]
    public async Task GetEventStats_RecentFrom_CountsStartupEvents()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var stats = await connection.User.GetEventStatsAsync(new EventStatsRequest { From = DateTimeOffset.UtcNow.AddDays(-1) }, Ct);

        Assert.True(stats.Total > 0);
        Assert.Equal(stats.Total, stats.ByCategory.Values.Sum());
        Assert.Equal(stats.Total, stats.Info + stats.Warning + stats.Critical);
    }

    [Fact]
    public async Task GetEventStats_FromOlderThan90Days_InvalidArgument()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() =>
            connection.User.GetEventStatsAsync(new EventStatsRequest { From = DateTimeOffset.UtcNow.AddDays(-91) }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.Code);
    }

    [Fact]
    public async Task QueryMutations_NoRecords_ReturnsEmptyPage()
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var page = await connection.User.QueryMutationsAsync(new MutationQueryRequest(), Ct);

        Assert.Empty(page.Items);
        Assert.Null(page.NextBeforeId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(MutationQueryRequest.MaxLimit + 1)]
    public async Task QueryMutations_LimitOutOfRange_InvalidArgument(int limit)
    {
        await using var server = await StartAsync();
        await using var connection = await server.ConnectAsync(PipeChannel.User, Ct);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() =>
            connection.User.QueryMutationsAsync(new MutationQueryRequest { Limit = limit }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ex.Code);
    }
}
