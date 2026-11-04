using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Core;
using Bulwark.Ipc;
using Bulwark.Testing;

using Microsoft.Extensions.Time.Testing;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class RoundTripTests
{
    private static CancellationTokenSource NewTimeout()
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.CancelAfter(TimeSpan.FromSeconds(30));
        return source;
    }

    // 不经过代理，直接以原始 JSON-RPC 调用，验证确切的线路方法名
    private static async Task<JsonRpc> ConnectRawAsync(IpcTestServer server, PipeChannel channel, CancellationToken cancellationToken)
    {
        var pipe = new NamedPipeClientStream(
            ".",
            PipeNames.Get(channel, development: true, server.Suffix),
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        try
        {
            await pipe.ConnectAsync(3000, cancellationToken);
            var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(pipe, BulwarkJson.CreateFormatter()));
            rpc.StartListening();
            return rpc;
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
    }

    [Fact]
    public async Task RoundTrip_WireMethodName_IsUserGetServerInfo()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        using var rpc = await ConnectRawAsync(server, PipeChannel.User, timeout.Token);

        var info = await rpc.InvokeWithCancellationAsync<ServerInfo>("user.getServerInfo", cancellationToken: timeout.Token);

        Assert.Equal(ApiInfo.Version, info.ApiVersion);
    }

    [Fact]
    public async Task RoundTrip_UnprefixedMethodName_IsNotFound()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        using var rpc = await ConnectRawAsync(server, PipeChannel.User, timeout.Token);

        await Assert.ThrowsAsync<RemoteMethodNotFoundException>(
            () => rpc.InvokeWithCancellationAsync<ServerInfo>("GetServerInfoAsync", cancellationToken: timeout.Token));
    }

    [Fact]
    public async Task RoundTrip_UserPipeAdminMethod_IsNotFound()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        using var rpc = await ConnectRawAsync(server, PipeChannel.User, timeout.Token);

        await Assert.ThrowsAsync<RemoteMethodNotFoundException>(
            () => rpc.InvokeWithCancellationAsync<object>("admin.anything", cancellationToken: timeout.Token));
    }

    [Fact]
    public async Task RoundTrip_WhoAmIOnTheWire_UsesCamelCasePropertyNames()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        using var rpc = await ConnectRawAsync(server, PipeChannel.User, timeout.Token);

        var json = await rpc.InvokeWithCancellationAsync<JsonElement>("user.whoAmI", cancellationToken: timeout.Token);

        Assert.Equal(JsonValueKind.Object, json.ValueKind);
        Assert.True(json.TryGetProperty("userSid", out _));
        Assert.True(json.TryGetProperty("isElevatedAdministrator", out _));
        Assert.Equal("User", json.GetProperty("channel").GetString());
    }

    [Fact]
    public async Task RoundTrip_GetServerInfo_ReturnsVersionAndUptime()
    {
        using var timeout = NewTimeout();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));
        await using var server = await IpcTestServer.StartAsync(timeout.Token, clock);
        await using var connection = await server.ConnectAsync(PipeChannel.User, timeout.Token);

        var first = await connection.User.GetServerInfoAsync(timeout.Token);
        clock.Advance(TimeSpan.FromSeconds(125));
        var second = await connection.User.GetServerInfoAsync(timeout.Token);

        Assert.Equal(ProductInfo.Version, first.ProductVersion);
        Assert.Equal(ApiInfo.Version, first.ApiVersion);
        Assert.Equal("Development", first.Environment);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), first.StartedAtUtc);
        Assert.Equal(0, first.UptimeSeconds);
        Assert.Equal(125, second.UptimeSeconds);
    }

    [Fact]
    public async Task UserPipe_WhoAmI_ReturnsCurrentUser()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        await using var connection = await server.ConnectAsync(PipeChannel.User, timeout.Token);

        var caller = await connection.User.WhoAmIAsync(timeout.Token);

        using var identity = WindowsIdentity.GetCurrent();
        Assert.Equal(identity.User?.Value, caller.UserSid);
        Assert.False(string.IsNullOrEmpty(caller.UserName));
        Assert.Equal(Environment.ProcessId, caller.ProcessId);
        Assert.Equal("User", caller.Channel);
        Assert.False(caller.IsLocalSystem);
    }

    [Fact]
    public async Task UserPipe_AdminProperty_ThrowsInvalidOperation()
    {
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        await using var connection = await server.ConnectAsync(PipeChannel.User, timeout.Token);

        Assert.Throws<InvalidOperationException>(() => connection.Admin);
    }

    [Fact]
    public async Task AdminPipe_NotElevated_ConnectDenied()
    {
        TestEnvironment.SkipIfElevated();
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);

        var ex = await Assert.ThrowsAsync<BulwarkRpcException>(() => server.ConnectAsync(PipeChannel.Admin, timeout.Token));

        Assert.Equal(RpcErrorCodes.AccessDenied, ex.Code);
        Assert.IsType<UnauthorizedAccessException>(ex.InnerException);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.RequiresAdmin)]
    public async Task AdminPipe_Elevated_WhoAmIReportsAdmin()
    {
        TestEnvironment.SkipUnlessElevated();
        using var timeout = NewTimeout();
        await using var server = await IpcTestServer.StartAsync(timeout.Token);
        await using var connection = await server.ConnectAsync(PipeChannel.Admin, timeout.Token);

        var caller = await connection.User.WhoAmIAsync(timeout.Token);

        Assert.True(caller.IsElevatedAdministrator);
        Assert.Equal("Admin", caller.Channel);
        Assert.NotNull(connection.Admin);
    }
}
