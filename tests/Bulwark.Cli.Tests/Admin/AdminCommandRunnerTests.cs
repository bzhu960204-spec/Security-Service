using Bulwark.Cli.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Admin;

public sealed class AdminCommandRunnerTests : IDisposable
{
    private readonly AdminHarness _harness = new();

    private static CancellationToken Ct => AdminHarness.Ct;

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task RunAsync_NotElevated_Returns3WithoutConnecting()
    {
        _harness.Elevation.IsElevated.Returns(false);
        var called = false;

        var exitCode = await AdminCommandRunner.RunAsync(_harness.Context, (_, _) => { called = true; return Task.FromResult(0); }, Ct);

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        Assert.False(called);
        Assert.Empty(_harness.Connections.ReceivedCalls());
        Assert.Equal(AdminCommandRunner.NotElevatedText, _harness.Error.ToString().Trim());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_Elevated_ConnectsAdminPipeAndReturnsActionExitCode(bool development)
    {
        using var harness = new AdminHarness(development);
        IAdminApi? passed = null;

        var exitCode = await AdminCommandRunner.RunAsync(harness.Context, (admin, _) => { passed = admin; return Task.FromResult(5); }, Ct);

        Assert.Equal(5, exitCode);
        Assert.Same(harness.Admin, passed);
        await harness.Connections.Received(1).ConnectAsync(PipeChannel.Admin, development, Arg.Any<CancellationToken>());
        await harness.Connection.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData(RpcErrorCodes.ServiceUnavailable, ExitCodes.ServiceUnavailable)]
    [InlineData(RpcErrorCodes.AccessDenied, ExitCodes.AccessDenied)]
    [InlineData(RpcErrorCodes.InvalidArgument, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.NotFound, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.FeatureDisabled, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.Conflict, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.RateLimited, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.VersionMismatch, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.InternalError, ExitCodes.GeneralError)]
    public async Task RunAsync_ActionThrowsRpcException_MapsExitCodeAndPrintsOnlyTheMessage(int code, int expected)
    {
        var exitCode = await AdminCommandRunner.RunAsync(
            _harness.Context,
            (_, _) => throw new BulwarkRpcException(code, "功能不存在。", innerException: new InvalidOperationException("internal detail")),
            Ct);

        Assert.Equal(expected, exitCode);
        Assert.Equal("功能不存在。", _harness.Error.ToString().Trim());
        Assert.Empty(_harness.Output.ToString());
    }

    [Fact]
    public async Task RunAsync_RpcExceptionWithCorrelationId_AppendsIt()
    {
        var exitCode = await AdminCommandRunner.RunAsync(
            _harness.Context,
            (_, _) => throw new BulwarkRpcException(RpcErrorCodes.InternalError, "服务内部错误", "abc123"),
            Ct);

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Equal("服务内部错误（关联 ID：abc123）", _harness.Error.ToString().Trim());
    }

    [Fact]
    public async Task RunAsync_ConnectFailsServiceUnavailable_Returns4()
    {
        _harness.Connections.ConnectAsync(Arg.Any<PipeChannel>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接壁垒服务，请确认服务正在运行。"));

        var exitCode = await AdminCommandRunner.RunAsync(_harness.Context, (_, _) => Task.FromResult(0), Ct);

        Assert.Equal(ExitCodes.ServiceUnavailable, exitCode);
        Assert.Equal("无法连接壁垒服务，请确认服务正在运行。", _harness.Error.ToString().Trim());
    }

    [Fact]
    public async Task RunAsync_ServerIdentityRejected_Returns1WithForgedServiceHint()
    {
        _harness.Connections.ConnectAsync(Arg.Any<PipeChannel>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ServerIdentityException("image path mismatch"));

        var exitCode = await AdminCommandRunner.RunAsync(_harness.Context, (_, _) => Task.FromResult(0), Ct);

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Equal(AdminCommandRunner.ForgedServiceText, _harness.Error.ToString().Trim());
        Assert.DoesNotContain("image path mismatch", _harness.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunUserAsync_NotElevated_StillConnectsUserPipe()
    {
        _harness.Elevation.IsElevated.Returns(false);

        var exitCode = await AdminCommandRunner.RunUserAsync(_harness.Context, (_, _) => Task.FromResult(0), Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.User, true, Arg.Any<CancellationToken>());
    }
}
