using System.IO;

using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.AdminCommands;

/// <summary>
/// 桥接方法 shell.runAdminCommand 的实现（ADR-0009 §5.2）：校验 → （自定义扫描时）系统文件夹对话框 →
/// 经 UAC 启动 Desktop 所在目录下的 bulwark-cli.exe → 把退出码映射为结果。同一时间只允许一个命令。
/// </summary>
internal sealed partial class AdminCommandService
{
    internal const string CliFileName = "bulwark-cli.exe";
    internal const string DevelopmentArgument = "--dev";
    internal const int NotStartedExitCode = -1;
    internal const string UnsupportedFolderMessage = "不支持该文件夹：只能扫描本机磁盘上的文件夹。";

    private readonly IElevatedProcessLauncher _launcher;
    private readonly IFolderPicker _folderPicker;
    private readonly bool _development;
    private readonly string _cliPath;
    private readonly ILogger<AdminCommandService> _logger;
    private int _running;

    public AdminCommandService(
        IElevatedProcessLauncher launcher,
        IFolderPicker folderPicker,
        bool development,
        ILogger<AdminCommandService> logger)
        : this(launcher, folderPicker, development, Path.Combine(AppContext.BaseDirectory, CliFileName), logger)
    {
    }

    internal AdminCommandService(
        IElevatedProcessLauncher launcher,
        IFolderPicker folderPicker,
        bool development,
        string cliPath,
        ILogger<AdminCommandService> logger)
    {
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(folderPicker);
        ArgumentException.ThrowIfNullOrEmpty(cliPath);
        ArgumentNullException.ThrowIfNull(logger);

        _launcher = launcher;
        _folderPicker = folderPicker;
        _development = development;
        _cliPath = cliPath;
        _logger = logger;
    }

    /// <summary>参数无效 → InvalidArgument；已有命令在进行 → Conflict（均为 <see cref="BulwarkRpcException"/>）。</summary>
    public async Task<AdminCommandResult> RunAsync(AdminCommandRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
        {
            throw new BulwarkRpcException(RpcErrorCodes.Conflict, "另一个管理员操作正在进行，请等待它完成。");
        }

        try
        {
            return await RunExclusiveAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    private async Task<AdminCommandResult> RunExclusiveAsync(AdminCommandRequest request, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> arguments;
        var requestValidated = false;
        try
        {
            // 先校验网页传来的请求，再弹对话框
            AdminCommandBuilder.ValidateRequest(request);
            requestValidated = true;

            string? customScanPath = null;
            if (request.Command == AdminCommand.DefenderCustomScan)
            {
                customScanPath = await _folderPicker.PickFolderAsync(cancellationToken).ConfigureAwait(false);
                if (customScanPath is null)
                {
                    return NotStarted(AdminCommandOutcome.Cancelled);
                }
            }

            arguments = AdminCommandBuilder.Build(request, customScanPath);
        }
        catch (ArgumentException ex)
        {
            LogRejected(ex, request.Command);

            // 请求本身合法、用户在对话框中选了不支持的文件夹：给出用户能理解的说明（ADR-0009 §5.2）
            var message = requestValidated && request.Command == AdminCommand.DefenderCustomScan
                ? UnsupportedFolderMessage
                : "管理员操作的参数无效。";
            throw new BulwarkRpcException(RpcErrorCodes.InvalidArgument, message, innerException: ex);
        }

        // 紧急开关总是作用于本机安装的服务和 %ProgramData% 中的标记，不加 --dev
        if (_development && request.Command != AdminCommand.Panic)
        {
            arguments = [.. arguments, DevelopmentArgument];
        }

        if (!File.Exists(_cliPath))
        {
            LogCliMissing(request.Command);
            return NotStarted(AdminCommandOutcome.Failed);
        }

        int exitCode;
        try
        {
            exitCode = await _launcher.RunElevatedAsync(_cliPath, arguments, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogElevationDeclined(request.Command);
            return NotStarted(AdminCommandOutcome.Cancelled);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            LogLaunchFailed(ex, request.Command);
            return NotStarted(AdminCommandOutcome.Failed);
        }

        var outcome = MapExitCode(exitCode);
        LogFinished(request.Command, exitCode, outcome);
        return new AdminCommandResult { Outcome = outcome, ExitCode = exitCode };
    }

    internal static AdminCommandOutcome MapExitCode(int exitCode) => exitCode switch
    {
        0 => AdminCommandOutcome.Succeeded,
        5 => AdminCommandOutcome.PartiallySucceeded,
        3 => AdminCommandOutcome.Denied,
        4 => AdminCommandOutcome.ServiceUnavailable,
        _ => AdminCommandOutcome.Failed,
    };

    private static AdminCommandResult NotStarted(AdminCommandOutcome outcome) =>
        new() { Outcome = outcome, ExitCode = NotStartedExitCode };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected admin command {Command}: invalid arguments")]
    private partial void LogRejected(Exception exception, AdminCommand command);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cannot run admin command {Command}: bulwark-cli.exe was not found next to the Desktop executable")]
    private partial void LogCliMissing(AdminCommand command);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin command {Command} was cancelled at the elevation prompt")]
    private partial void LogElevationDeclined(AdminCommand command);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to launch admin command {Command}")]
    private partial void LogLaunchFailed(Exception exception, AdminCommand command);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin command {Command} exited with code {ExitCode} ({Outcome})")]
    private partial void LogFinished(AdminCommand command, int exitCode, AdminCommandOutcome outcome);
}
