using Microsoft.Extensions.Logging;

namespace Bulwark.Cli.Installation;

/// <summary>install / uninstall 的诊断日志（英文，ADR-0007）。</summary>
internal static partial class InstallerLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Install started from {SourceDirectory}")]
    public static partial void InstallStarted(ILogger logger, string sourceDirectory);

    [LoggerMessage(Level = LogLevel.Information, Message = "Install step started: {Step}")]
    public static partial void StepStarted(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Information, Message = "Install step completed: {Step}")]
    public static partial void StepCompleted(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Error, Message = "Install step failed: {Step}")]
    public static partial void StepFailed(ILogger logger, string step, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Event log source {Source} already exists; it will be kept")]
    public static partial void EventSourceAlreadyExists(ILogger logger, string source);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Server not reachable yet, retrying")]
    public static partial void ServerNotReachableYet(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rollback step completed: {Step}")]
    public static partial void RollbackStepCompleted(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Error, Message = "Rollback step failed: {Step}")]
    public static partial void RollbackStepFailed(ILogger logger, string step, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Install completed, service version {Version}")]
    public static partial void InstallCompleted(ILogger logger, string version);

    [LoggerMessage(Level = LogLevel.Information, Message = "Uninstall started (purgeData={PurgeData}, keepFiles={KeepFiles})")]
    public static partial void UninstallStarted(ILogger logger, bool purgeData, bool keepFiles);

    [LoggerMessage(Level = LogLevel.Information, Message = "Uninstall step completed: {Step}")]
    public static partial void UninstallStepCompleted(ILogger logger, string step);

    [LoggerMessage(Level = LogLevel.Error, Message = "Uninstall step failed: {Step}")]
    public static partial void UninstallStepFailed(ILogger logger, string step, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Uninstall finished with {FailureCount} failed step(s)")]
    public static partial void UninstallFinished(ILogger logger, int failureCount);
}
