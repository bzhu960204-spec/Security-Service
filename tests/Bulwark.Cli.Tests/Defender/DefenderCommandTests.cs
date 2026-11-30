using Bulwark.Cli.Defender;
using Bulwark.Cli.Tests.Admin;
using Bulwark.Contracts;
using Bulwark.Ipc;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Cli.Tests.Defender;

public sealed class DefenderCommandTests : IDisposable
{
    private readonly AdminHarness _harness = new();

    private static CancellationToken Ct => AdminHarness.Ct;

    public void Dispose() => _harness.Dispose();

    [Theory]
    [InlineData(false, false, null)]
    [InlineData(true, true, null)]
    [InlineData(true, false, @"C:\Users")]
    [InlineData(false, true, @"C:\Users")]
    [InlineData(false, false, "")]
    public async Task Scan_NotExactlyOneKind_Returns2WithoutConnecting(bool quick, bool full, string? custom)
    {
        var exitCode = await DefenderCommand.ScanAsync(quick, full, custom, _harness.Context, Ct);

        Assert.Equal(ExitCodes.UsageError, exitCode);
        Assert.Equal(DefenderCommand.ScanUsageText, _harness.Error.ToString().Trim());
        Assert.Empty(_harness.Connections.ReceivedCalls());
    }

    [Theory]
    [InlineData(true, DefenderScanKind.Quick)]
    [InlineData(false, DefenderScanKind.Full)]
    public async Task Scan_QuickOrFull_UsesUserPipeWithoutElevation(bool quick, DefenderScanKind expected)
    {
        _harness.Elevation.IsElevated.Returns(false);
        _harness.User.StartDefenderScanAsync(Arg.Any<StartDefenderScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MutationResult { Disposition = MutationDispositionValue.Applied, MutationId = 3, Message = "已开始扫描" });

        var exitCode = await DefenderCommand.ScanAsync(quick, !quick, null, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.User.Received(1).StartDefenderScanAsync(new StartDefenderScanRequest { Kind = expected }, Arg.Any<CancellationToken>());
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.User, true, Arg.Any<CancellationToken>());
        Assert.Equal(DefenderCommand.ScanStartedText, _harness.Output.ToString().Trim());
    }

    [Fact]
    public async Task Scan_CustomAsAdmin_UsesAdminPipeWithPathUnchanged()
    {
        _harness.Admin.StartDefenderCustomScanAsync(Arg.Any<CustomScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MutationResult { Disposition = MutationDispositionValue.Applied, MutationId = 4 });

        var exitCode = await DefenderCommand.ScanAsync(false, false, @"C:\带 空格\Users", _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.Admin.Received(1).StartDefenderCustomScanAsync(new CustomScanRequest { Path = @"C:\带 空格\Users" }, Arg.Any<CancellationToken>());
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.Admin, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Scan_CustomNotElevated_Returns3WithoutConnecting()
    {
        _harness.Elevation.IsElevated.Returns(false);

        var exitCode = await DefenderCommand.ScanAsync(false, false, @"C:\Users", _harness.Context, Ct);

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        Assert.Empty(_harness.Connections.ReceivedCalls());
    }

    [Theory]
    [InlineData(MutationDispositionValue.Applied, ExitCodes.Success)]
    [InlineData(MutationDispositionValue.Simulated, ExitCodes.Success)]
    [InlineData(MutationDispositionValue.Skipped, ExitCodes.GeneralError)]
    [InlineData(MutationDispositionValue.Failed, ExitCodes.GeneralError)]
    public async Task Update_ResultDisposition_IsMappedToExitCode(MutationDispositionValue disposition, int expected)
    {
        _harness.User.UpdateDefenderSignaturesAsync(Arg.Any<CancellationToken>())
            .Returns(new MutationResult { Disposition = disposition, Message = "执行失败（关联 ID：abcd）" });

        var exitCode = await DefenderCommand.UpdateAsync(_harness.Context, Ct);

        Assert.Equal(expected, exitCode);
        var text = _harness.Output.ToString() + _harness.Error.ToString();
        Assert.False(string.IsNullOrWhiteSpace(text));
        if (disposition == MutationDispositionValue.Skipped)
        {
            Assert.Equal(DefenderCommand.SkippedText, _harness.Error.ToString().Trim());
        }
    }

    [Theory]
    [InlineData(RpcErrorCodes.RateLimited, "请求过于频繁，请稍后再试。")]
    [InlineData(RpcErrorCodes.Conflict, "已有扫描正在进行，请等扫描结束后再试。")]
    public async Task Scan_ServerRejects_Returns1AndPrintsServerMessage(int code, string message)
    {
        _harness.User.StartDefenderScanAsync(Arg.Any<StartDefenderScanRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(code, message, "corr1"));

        var exitCode = await DefenderCommand.ScanAsync(true, false, null, _harness.Context, Ct);

        Assert.Equal(ExitCodes.GeneralError, exitCode);
        Assert.Contains(message, _harness.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_Available_PrintsStatusAndCurrentScan()
    {
        _harness.User.GetDefenderStatusAsync(Arg.Any<CancellationToken>()).Returns(new DefenderStatusInfo
        {
            Available = true,
            AmRunningMode = "Passive",
            AntivirusEnabled = true,
            RealTimeProtectionEnabled = false,
            BehaviorMonitorEnabled = true,
            SignatureVersion = "1.421.1.0",
            CurrentScan = new DefenderOperationInfo { Operation = DefenderOperationKind.QuickScan, StartedAt = DateTimeOffset.UnixEpoch },
        });

        var exitCode = await DefenderCommand.StatusAsync(asJson: false, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        var output = _harness.Output.ToString();
        Assert.Contains("运行模式：Passive", output, StringComparison.Ordinal);
        Assert.Contains("实时保护：关闭", output, StringComparison.Ordinal);
        Assert.Contains("正在进行：快速扫描", output, StringComparison.Ordinal);
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.User, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_Unavailable_PrintsReasonAndSucceeds()
    {
        _harness.User.GetDefenderStatusAsync(Arg.Any<CancellationToken>()).Returns(new DefenderStatusInfo
        {
            Available = false,
            UnavailableReason = "未找到 Microsoft Defender",
            AntivirusEnabled = false,
            RealTimeProtectionEnabled = false,
            BehaviorMonitorEnabled = false,
        });

        var exitCode = await DefenderCommand.StatusAsync(asJson: false, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal("Defender 不可用：未找到 Microsoft Defender", _harness.Output.ToString().Trim());
    }

    [Fact]
    public async Task Threats_NotElevated_Returns3WithoutConnecting()
    {
        _harness.Elevation.IsElevated.Returns(false);

        var exitCode = await DefenderCommand.ThreatsAsync(asJson: false, _harness.Context, Ct);

        Assert.Equal(ExitCodes.AccessDenied, exitCode);
        Assert.Empty(_harness.Connections.ReceivedCalls());
    }

    [Fact]
    public async Task Threats_Elevated_UsesAdminPipeAndPrintsResources()
    {
        _harness.Admin.GetDefenderThreatDetailsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new DefenderThreatDetailInfo
            {
                ThreatId = 1,
                ThreatName = "Virus:DOS/EICAR_Test_File",
                SeverityId = 5,
                DetectedAt = DateTimeOffset.UnixEpoch,
                ActionTaken = "已隔离",
                Resources = [@"file:_C:\Users\test\eicar.com"],
                IsActive = false,
            },
        ]);

        var exitCode = await DefenderCommand.ThreatsAsync(asJson: false, _harness.Context, Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.Connections.Received(1).ConnectAsync(PipeChannel.Admin, true, Arg.Any<CancellationToken>());
        var output = _harness.Output.ToString();
        Assert.Contains("Virus:DOS/EICAR_Test_File  已隔离", output, StringComparison.Ordinal);
        Assert.Contains(@"    file:_C:\Users\test\eicar.com", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Parse_ScanCustom_InvokesAdminCommandWithPath()
    {
        _harness.Admin.StartDefenderCustomScanAsync(Arg.Any<CustomScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MutationResult { Disposition = MutationDispositionValue.Applied });
        var command = DefenderCommand.Create(_ => _harness.Context);

        var exitCode = await command.Parse(["scan", "--custom", @"D:\Data", "--dev"]).InvokeAsync(cancellationToken: Ct);

        Assert.Equal(ExitCodes.Success, exitCode);
        await _harness.Admin.Received(1).StartDefenderCustomScanAsync(new CustomScanRequest { Path = @"D:\Data" }, Arg.Any<CancellationToken>());
    }
}
