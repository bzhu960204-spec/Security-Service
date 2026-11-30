using System.Text.Json;

using Bulwark.Cli.Status;
using Bulwark.Contracts;
using Bulwark.Ipc;
using Bulwark.Platform.Windows.Services;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Status;

public sealed class StatusCommandTests
{
    private readonly IServiceManager _services = Substitute.For<IServiceManager>();
    private readonly IServerInfoProbe _probe = Substitute.For<IServerInfoProbe>();

    [Fact]
    public async Task Status_InstalledAndReachable_JsonHasAllFields()
    {
        _services.QueryAsync(BulwarkServiceInfo.ServiceName, Arg.Any<CancellationToken>())
            .Returns(new ServiceDetails("Running", "Automatic", "\"C:\\Program Files\\Bulwark\\Bulwark.Service.exe\""));
        _probe.GetServerInfoAsync(false, Arg.Any<CancellationToken>()).Returns(CreateServerInfo(ApiInfo.Version));

        var (exitCode, json) = await RunJsonAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        var root = json.RootElement;
        Assert.True(root.GetProperty("installed").GetBoolean());
        Assert.Equal("Running", root.GetProperty("state").GetString());
        Assert.Equal("Automatic", root.GetProperty("startType").GetString());
        Assert.Equal("\"C:\\Program Files\\Bulwark\\Bulwark.Service.exe\"", root.GetProperty("binaryPath").GetString());
        var ipc = root.GetProperty("ipc");
        Assert.True(ipc.GetProperty("reachable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, ipc.GetProperty("error").ValueKind);
        Assert.Equal("0.1.0", ipc.GetProperty("serverInfo").GetProperty("productVersion").GetString());

        var report = JsonSerializer.Deserialize<StatusReport>(json.RootElement.GetRawText(), BulwarkJson.Options);
        Assert.NotNull(report);
        Assert.Equal(42, report.Ipc.ServerInfo?.UptimeSeconds);
    }

    [Fact]
    public async Task Status_NotInstalledAndUnreachable_ReturnsSuccessWithReason()
    {
        _services.QueryAsync(BulwarkServiceInfo.ServiceName, Arg.Any<CancellationToken>()).Returns((ServiceDetails?)null);
        _probe.GetServerInfoAsync(false, Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "unavailable"));

        var (exitCode, json) = await RunJsonAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        var root = json.RootElement;
        Assert.False(root.GetProperty("installed").GetBoolean());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("state").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("binaryPath").ValueKind);
        Assert.False(root.GetProperty("ipc").GetProperty("reachable").GetBoolean());
        Assert.Equal(StatusCommand.ServiceUnavailableReason, root.GetProperty("ipc").GetProperty("error").GetString());
    }

    [Fact]
    public async Task Status_ServerIdentityFails_ReportsIdentityReason()
    {
        _probe.GetServerInfoAsync(false, Arg.Any<CancellationToken>()).ThrowsAsync(new ServerIdentityException("fake"));

        var (_, json) = await RunJsonAsync();

        Assert.Equal(StatusCommand.ServerIdentityReason, json.RootElement.GetProperty("ipc").GetProperty("error").GetString());
    }

    [Fact]
    public async Task Status_ApiVersionDiffers_ReportsVersionMismatch()
    {
        _probe.GetServerInfoAsync(false, Arg.Any<CancellationToken>()).Returns(CreateServerInfo(ApiInfo.Version + 1));

        var (_, json) = await RunJsonAsync();

        var ipc = json.RootElement.GetProperty("ipc");
        Assert.False(ipc.GetProperty("reachable").GetBoolean());
        Assert.Equal(StatusCommand.VersionMismatchReason, ipc.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Status_TextOutput_NotInstalled_SaysSo()
    {
        _probe.GetServerInfoAsync(false, Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.ServiceUnavailable, "unavailable"));
        using var output = new StringWriter();

        var exitCode = await StatusCommand.RunAsync(
            asJson: false, development: false, _services, _probe, output, TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("未安装", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_Reachable_IncludesSafetyCeilingAndSources()
    {
        _probe.GetServerInfoAsync(true, Arg.Any<CancellationToken>()).Returns(CreateServerInfo(ApiInfo.Version));
        _probe.GetSafetyStatusAsync(true, Arg.Any<CancellationToken>()).Returns(new SafetyStatus
        {
            Ceiling = SafetyCeiling.Off,
            Sources = [new SafetySource { Name = "EnvironmentVariable", Ceiling = SafetyCeiling.Off, Detail = "BULWARK_SAFETY_CEILING=Off" }],
            PanicInProgress = false,
            DegradedMode = false,
        });
        using var output = new StringWriter();

        await StatusCommand.RunAsync(asJson: false, development: true, _services, _probe, output, TestContext.Current.CancellationToken);

        var text = output.ToString();
        Assert.Contains("安全上限：已完全禁用（Off）", text, StringComparison.Ordinal);
        Assert.Contains("环境变量 BULWARK_SAFETY_CEILING：Off", text, StringComparison.Ordinal);
    }

    private async Task<(int ExitCode, JsonDocument Json)> RunJsonAsync()
    {
        using var output = new StringWriter();
        var exitCode = await StatusCommand.RunAsync(
            asJson: true, development: false, _services, _probe, output, TestContext.Current.CancellationToken);
        return (exitCode, JsonDocument.Parse(output.ToString()));
    }

    private static ServerInfo CreateServerInfo(int apiVersion) => new()
    {
        ProductVersion = "0.1.0",
        ApiVersion = apiVersion,
        Environment = "Production",
        StartedAtUtc = DateTimeOffset.UnixEpoch,
        UptimeSeconds = 42,
    };
}
