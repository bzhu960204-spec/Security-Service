using Bulwark.Cli.Features;
using Bulwark.Cli.Tests.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Features;

public sealed class FeatureCommandTests : IDisposable
{
    private readonly AdminHarness _harness = new();

    private static CancellationToken Ct => AdminHarness.Ct;

    public void Dispose() => _harness.Dispose();

    private static SafetyStatus Safety(SafetyCeiling ceiling) => new()
    {
        Ceiling = ceiling,
        Sources = [],
        PanicInProgress = false,
        DegradedMode = false,
    };

    [Theory]
    [InlineData("Strict")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData("Enforce ")]
    public async Task SetMode_InvalidMode_Returns2WithoutConnecting(string mode)
    {
        var exitCode = await FeatureCommand.SetModeAsync("autostart.guard", mode, _harness.Context, Ct);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Equal(FeatureCommand.InvalidModeText, _harness.Error.ToString().Trim());
        Assert.Empty(_harness.Connections.ReceivedCalls());
    }

    [Theory]
    [InlineData("Audit", FeatureMode.Audit)]
    [InlineData("disabled", FeatureMode.Disabled)]
    [InlineData("LEARN", FeatureMode.Learn)]
    public async Task SetMode_ValidMode_CallsAdminApi(string mode, FeatureMode expected)
    {
        var exitCode = await FeatureCommand.SetModeAsync("autostart.guard", mode, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.Admin.Received(1).SetFeatureModeAsync(
            new SetFeatureModeRequest { Feature = "autostart.guard", Mode = expected },
            Arg.Any<CancellationToken>());
        Assert.DoesNotContain("安全上限", _harness.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetMode_NotElevated_Returns3()
    {
        _harness.Elevation.IsElevated.Returns(false);

        var exitCode = await FeatureCommand.SetModeAsync("autostart.guard", "Audit", _harness.Context, Ct);

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        Assert.Empty(_harness.Admin.ReceivedCalls());
    }

    [Fact]
    public async Task SetMode_Enforce_PrintsCurrentCeilingReadFromUserPipe()
    {
        _harness.User.GetSafetyStatusAsync(Arg.Any<CancellationToken>()).Returns(Safety(SafetyCeiling.ObserveOnly));

        var exitCode = await FeatureCommand.SetModeAsync("autostart.guard", "Enforce", _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("有效模式仍受安全上限限制；当前上限：只记录模式", _harness.Output.ToString(), StringComparison.Ordinal);
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.User, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetMode_EnforceAndUserPipeUnavailable_StillSucceedsWithUnknownCeiling()
    {
        _harness.User.GetSafetyStatusAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "无法连接"));

        var exitCode = await FeatureCommand.SetModeAsync("autostart.guard", "Enforce", _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("当前上限：未知", _harness.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetMode_ServiceRejects_DoesNotPrintCeilingHint()
    {
        _harness.Admin.SetFeatureModeAsync(Arg.Any<SetFeatureModeRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.NotFound, "功能不存在。"));

        var exitCode = await FeatureCommand.SetModeAsync("no.such", "Enforce", _harness.Context, Ct);

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.DoesNotContain("安全上限", _harness.Output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restart_CallsAdminApi()
    {
        var exitCode = await FeatureCommand.RestartAsync("defender.monitor", _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.Admin.Received(1).RestartFeatureAsync(new FeatureRequest { Feature = "defender.monitor" }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task List_NotElevated_UsesUserPipeAndPrintsFeatures()
    {
        _harness.Elevation.IsElevated.Returns(false);
        _harness.User.GetFeaturesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new FeatureInfo
            {
                Id = "autostart.guard",
                DisplayName = "自启动守护",
                Description = "监控与回滚",
                ConfiguredMode = FeatureMode.Enforce,
                EffectiveMode = FeatureMode.Audit,
                HasRunner = true,
                State = FeatureState.Faulted,
                LastError = "运行失败",
                ConsecutiveFailures = 2,
            },
        ]);

        var exitCode = await FeatureCommand.ListAsync(asJson: false, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        var output = _harness.Output.ToString();
        Assert.Contains("autostart.guard（自启动守护）：配置 拦截，有效 只记录，故障", output, StringComparison.Ordinal);
        Assert.Contains("最近错误：运行失败", output, StringComparison.Ordinal);
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.User, true, Arg.Any<CancellationToken>());
    }
}
