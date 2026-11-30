using System.Text.Json;

using Bulwark.Cli.Compliance;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Compliance;

public sealed class ComplianceCommandTests
{
    private readonly IComplianceClient _client = Substitute.For<IComplianceClient>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ComplianceCheckInfo Check(
        string id,
        string title,
        ComplianceCategoryValue category,
        ComplianceStatusValue status,
        string detail,
        string? recommendation = null) => new()
        {
            Id = id,
            Title = title,
            Category = category,
            Severity = ComplianceSeverityValue.High,
            Status = status,
            Detail = detail,
            Recommendation = recommendation,
        };

    private static ComplianceReportInfo Report() => new()
    {
        CollectedAt = new DateTimeOffset(2026, 11, 30, 4, 0, 0, TimeSpan.Zero),
        Overall = ComplianceStatusValue.Fail,
        Checks =
        [
            Check("firewall.profiles", "防火墙", ComplianceCategoryValue.Firewall, ComplianceStatusValue.Fail, "公用网络的防火墙已关闭", "打开防火墙"),
            Check("defender.realtime", "实时保护", ComplianceCategoryValue.Antivirus, ComplianceStatusValue.Pass, "实时保护已开启"),
            Check("defender.cloud", "云保护", ComplianceCategoryValue.Antivirus, ComplianceStatusValue.Warning, "云保护已关闭", "开启云保护"),
            Check("defender.tamper", "防篡改保护", ComplianceCategoryValue.Antivirus, ComplianceStatusValue.NotApplicable, "Defender 不是当前的主防护"),
            Check("hardening.smb1", "SMBv1 已关闭", ComplianceCategoryValue.Hardening, ComplianceStatusValue.Unknown, "无法确定"),
        ],
    };

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(bool json = false, bool run = false)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await ComplianceCommand.RunStatusAsync(json, development: true, run, _client, output, error, Ct);
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Status_Text_GroupsByCategoryWithSymbolsAndRecommendations()
    {
        _client.GetReportAsync(true, Arg.Any<CancellationToken>()).Returns(Report());

        var (exitCode, output, _) = await RunAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        var lines = output.Split(Environment.NewLine);
        Assert.StartsWith("总体：不达标（检查时间 ", lines[0], StringComparison.Ordinal);
        var antivirus = Array.IndexOf(lines, "【病毒防护】");
        var firewall = Array.IndexOf(lines, "【防火墙】");
        var hardening = Array.IndexOf(lines, "【系统加固】");
        Assert.True(antivirus > 0 && antivirus < firewall && firewall < hardening, output);
        Assert.Contains("  ✔ 实时保护：实时保护已开启", lines);
        Assert.Contains("  – 防篡改保护：Defender 不是当前的主防护", lines);
        Assert.Contains("  ? SMBv1 已关闭：无法确定", lines);
        var warning = Array.IndexOf(lines, "  ⚠ 云保护：云保护已关闭");
        Assert.Equal("      建议：开启云保护", lines[warning + 1]);
        var fail = Array.IndexOf(lines, "  ✘ 防火墙：公用网络的防火墙已关闭");
        Assert.Equal("      建议：打开防火墙", lines[fail + 1]);
        // 达标项不显示建议
        var pass = Array.IndexOf(lines, "  ✔ 实时保护：实时保护已开启");
        Assert.DoesNotContain("建议", lines[pass + 1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_Json_IsDeserializable()
    {
        _client.GetReportAsync(true, Arg.Any<CancellationToken>()).Returns(Report());

        var (exitCode, output, _) = await RunAsync(json: true);

        Assert.Equal(ExitCodes.Success, exitCode);
        var report = JsonSerializer.Deserialize<ComplianceReportInfo>(output, BulwarkJson.Options);
        Assert.NotNull(report);
        Assert.Equal(5, report.Checks.Count);
        Assert.Equal(ComplianceStatusValue.Fail, report.Overall);
        Assert.Contains("\"status\":\"Fail\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_NoReport_PrintsHint()
    {
        _client.GetReportAsync(true, Arg.Any<CancellationToken>()).Returns((ComplianceReportInfo?)null);

        var (exitCode, output, _) = await RunAsync();

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(ComplianceCommand.NoReportText, output.Trim());
    }

    [Fact]
    public async Task Status_Run_RunsCheckInsteadOfReadingLatest()
    {
        _client.RunAsync(true, Arg.Any<CancellationToken>()).Returns(Report());

        var (exitCode, _, _) = await RunAsync(run: true);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _client.Received(1).RunAsync(true, Arg.Any<CancellationToken>());
        await _client.DidNotReceiveWithAnyArgs().GetReportAsync(default, Ct);
    }

    [Theory]
    [InlineData(RpcErrorCodes.ServiceUnavailable, ExitCodes.ServiceUnavailable)]
    [InlineData(RpcErrorCodes.RateLimited, ExitCodes.GeneralError)]
    [InlineData(RpcErrorCodes.InternalError, ExitCodes.GeneralError)]
    public async Task Status_RpcError_MapsExitCodeAndWritesError(int code, int expectedExitCode)
    {
        _client.RunAsync(true, Arg.Any<CancellationToken>()).ThrowsAsync(new BulwarkRpcException(code, "服务内部错误"));

        var (exitCode, output, error) = await RunAsync(run: true);

        Assert.Equal(expectedExitCode, exitCode);
        Assert.Empty(output);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
