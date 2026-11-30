using System.ComponentModel;
using System.IO;

using Bulwark.Contracts;
using Bulwark.Desktop.AdminCommands;
using Bulwark.Ipc;
using Bulwark.Testing;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Desktop.Tests.AdminCommands;

public sealed class AdminCommandServiceTests : IDisposable
{
    private readonly TempDirectory _temp = TempDirectory.Create();
    private readonly IElevatedProcessLauncher _launcher = Substitute.For<IElevatedProcessLauncher>();
    private readonly IFolderPicker _picker = Substitute.For<IFolderPicker>();
    private readonly ListLogger<AdminCommandService> _logger = new();
    private readonly string _cliPath;

    public AdminCommandServiceTests()
    {
        _cliPath = Path.Combine(_temp.Path, AdminCommandService.CliFileName);
        File.WriteAllText(_cliPath, string.Empty);
        _launcher.RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(0);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AdminCommandRequest RestartRequest => new() { Command = AdminCommand.RestartFeature, Feature = "autostart.guard" };

    public void Dispose() => _temp.Dispose();

    private AdminCommandService CreateService(bool development = false, string? cliPath = null) =>
        new(_launcher, _picker, development, cliPath ?? _cliPath, _logger);

    private IReadOnlyList<string> LaunchedArguments() =>
        Assert.IsType<IReadOnlyList<string>>(_launcher.ReceivedCalls().Single().GetArguments()[1], exactMatch: false);

    [Fact]
    public async Task RunAsync_ValidRequest_LaunchesCliNextToDesktopWithBuiltArguments()
    {
        var result = await CreateService().RunAsync(RestartRequest, Ct);

        Assert.Equal(new AdminCommandResult { Outcome = AdminCommandOutcome.Succeeded, ExitCode = 0 }, result);
        await _launcher.Received(1).RunElevatedAsync(_cliPath, Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
        Assert.Equal(["feature", "restart", "autostart.guard"], LaunchedArguments());
    }

    [Fact]
    public async Task RunAsync_WhileAnotherCommandIsRunning_ThrowsConflict()
    {
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _launcher.RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(pending.Task);
        var service = CreateService();

        var first = service.RunAsync(RestartRequest, Ct);
        var conflict = await Assert.ThrowsAsync<BulwarkRpcException>(
            () => service.RunAsync(new AdminCommandRequest { Command = AdminCommand.Panic }, Ct));
        pending.SetResult(0);
        var firstResult = await first;
        var afterwards = await service.RunAsync(RestartRequest, Ct);

        Assert.Equal(RpcErrorCodes.Conflict, conflict.Code);
        Assert.Equal(AdminCommandOutcome.Succeeded, firstResult.Outcome);
        Assert.Equal(AdminCommandOutcome.Succeeded, afterwards.Outcome);
        await _launcher.Received(2).RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_InvalidRequest_ThrowsInvalidArgumentAndReleasesTheSlot()
    {
        var service = CreateService();

        var error = await Assert.ThrowsAsync<BulwarkRpcException>(
            () => service.RunAsync(RestartRequest with { Feature = "--dev" }, Ct));
        var next = await service.RunAsync(RestartRequest, Ct);

        Assert.Equal(RpcErrorCodes.InvalidArgument, error.Code);
        Assert.Equal(AdminCommandOutcome.Succeeded, next.Outcome);
        await _launcher.Received(1).RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunAsync_CustomScanDialogCancelled_ReturnsCancelledWithoutLaunching()
    {
        _picker.PickFolderAsync(Arg.Any<CancellationToken>()).Returns((string?)null);

        var result = await CreateService().RunAsync(new AdminCommandRequest { Command = AdminCommand.DefenderCustomScan }, Ct);

        Assert.Equal(new AdminCommandResult { Outcome = AdminCommandOutcome.Cancelled, ExitCode = -1 }, result);
        Assert.Empty(_launcher.ReceivedCalls());
    }

    [Fact]
    public async Task RunAsync_CustomScan_UsesPathFromDialogAsSingleArgument()
    {
        var folder = Path.Combine(_temp.Path, "scan me");
        Directory.CreateDirectory(folder);
        _picker.PickFolderAsync(Arg.Any<CancellationToken>()).Returns(folder);

        var result = await CreateService().RunAsync(new AdminCommandRequest { Command = AdminCommand.DefenderCustomScan }, Ct);

        Assert.Equal(AdminCommandOutcome.Succeeded, result.Outcome);
        Assert.Equal(["defender", "scan", "--custom", folder], LaunchedArguments());
    }

    [Fact]
    public async Task RunAsync_CustomScanDialogReturnsUncPath_ThrowsInvalidArgumentWithoutLaunching()
    {
        _picker.PickFolderAsync(Arg.Any<CancellationToken>()).Returns(@"\\server\share");

        var error = await Assert.ThrowsAsync<BulwarkRpcException>(
            () => CreateService().RunAsync(new AdminCommandRequest { Command = AdminCommand.DefenderCustomScan }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, error.Code);
        Assert.Equal(AdminCommandService.UnsupportedFolderMessage, error.Message);
        Assert.Empty(_launcher.ReceivedCalls());
    }

    [Fact]
    public async Task RunAsync_CustomScanWithFieldsFromPage_ThrowsBeforeShowingDialog()
    {
        var error = await Assert.ThrowsAsync<BulwarkRpcException>(
            () => CreateService().RunAsync(new AdminCommandRequest { Command = AdminCommand.DefenderCustomScan, Feature = "x" }, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, error.Code);
        Assert.NotEqual(AdminCommandService.UnsupportedFolderMessage, error.Message);
        Assert.Empty(_picker.ReceivedCalls());
    }

    [Fact]
    public async Task RunAsync_UserDeclinesUac_ReturnsCancelled()
    {
        _launcher.RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException("declined", new Win32Exception(1223)));

        var result = await CreateService().RunAsync(RestartRequest, Ct);

        Assert.Equal(new AdminCommandResult { Outcome = AdminCommandOutcome.Cancelled, ExitCode = -1 }, result);
    }

    [Fact]
    public async Task RunAsync_LaunchFails_ReturnsFailed()
    {
        _launcher.RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new Win32Exception(2));

        var result = await CreateService().RunAsync(RestartRequest, Ct);

        Assert.Equal(new AdminCommandResult { Outcome = AdminCommandOutcome.Failed, ExitCode = -1 }, result);
    }

    [Fact]
    public async Task RunAsync_CliMissing_ReturnsFailedWithoutLaunching()
    {
        var result = await CreateService(cliPath: Path.Combine(_temp.Path, "missing", AdminCommandService.CliFileName))
            .RunAsync(RestartRequest, Ct);

        Assert.Equal(new AdminCommandResult { Outcome = AdminCommandOutcome.Failed, ExitCode = -1 }, result);
        Assert.Empty(_launcher.ReceivedCalls());
    }

    [Theory]
    [InlineData(0, AdminCommandOutcome.Succeeded)]
    [InlineData(5, AdminCommandOutcome.PartiallySucceeded)]
    [InlineData(3, AdminCommandOutcome.Denied)]
    [InlineData(4, AdminCommandOutcome.ServiceUnavailable)]
    [InlineData(1, AdminCommandOutcome.Failed)]
    [InlineData(2, AdminCommandOutcome.Failed)]
    [InlineData(-1, AdminCommandOutcome.Failed)]
    [InlineData(1223, AdminCommandOutcome.Failed)]
    [InlineData(int.MinValue, AdminCommandOutcome.Failed)]
    public async Task RunAsync_ExitCode_IsMappedToOutcome(int exitCode, AdminCommandOutcome expected)
    {
        _launcher.RunElevatedAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns(exitCode);

        var result = await CreateService().RunAsync(RestartRequest, Ct);

        Assert.Equal(new AdminCommandResult { Outcome = expected, ExitCode = exitCode }, result);
    }

    [Fact]
    public async Task RunAsync_Development_AppendsDevArgument()
    {
        await CreateService(development: true).RunAsync(
            new AdminCommandRequest { Command = AdminCommand.SetFeatureMode, Feature = "autostart.guard", Mode = FeatureMode.Audit },
            Ct);

        Assert.Equal(["feature", "set-mode", "autostart.guard", "Audit", "--dev"], LaunchedArguments());
    }

    [Fact]
    public async Task RunAsync_DevelopmentPanic_DoesNotAppendDevArgument()
    {
        await CreateService(development: true).RunAsync(new AdminCommandRequest { Command = AdminCommand.Panic }, Ct);

        Assert.Equal(["panic", "--reason", "界面触发"], LaunchedArguments());
    }

    [Fact]
    public async Task RunAsync_Production_DoesNotAppendDevArgument()
    {
        await CreateService(development: false).RunAsync(RestartRequest, Ct);

        Assert.DoesNotContain("--dev", LaunchedArguments());
    }

    [Fact]
    public void CreateStartInfo_UsesRunasShellExecuteAndArgumentListOnly()
    {
        var startInfo = ElevatedProcessLauncher.CreateStartInfo(_cliPath, ["defender", "scan", "--custom", @"C:\a b\c ""d"""]);

        Assert.Equal(_cliPath, startInfo.FileName);
        Assert.True(startInfo.UseShellExecute);
        Assert.Equal("runas", startInfo.Verb);
        Assert.Empty(startInfo.Arguments);
        Assert.Equal(["defender", "scan", "--custom", @"C:\a b\c ""d"""], startInfo.ArgumentList);
    }
}
