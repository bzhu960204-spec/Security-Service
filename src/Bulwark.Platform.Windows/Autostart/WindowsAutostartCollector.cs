using System.Collections;

using Bulwark.Core.Autostart;

using Microsoft.Extensions.Logging;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 采集 ADR-0011 §2.1 位置表中的全部自启动项并检查签名。每个位置采集器独立运行、独立失败，整体限时 30 秒；
/// 失败或超时的位置记入 Errors，其余照常返回。除取消外不抛出异常。全部只读。
/// </summary>
public sealed partial class WindowsAutostartCollector : IAutostartCollector
{
    internal const string TimeoutReason = "读取超时";
    internal const string UserEnumerationReason = "无法枚举已登录的用户";

    internal static readonly TimeSpan CollectorTimeout = TimeSpan.FromSeconds(30);

    private readonly IReadOnlyList<IAutostartLocationCollector> _collectors;
    private readonly IFileSignatureInspector _signatures;
    private readonly TimeProvider _time;
    private readonly ILogger<WindowsAutostartCollector> _logger;

    public WindowsAutostartCollector(IFileSignatureInspector signatures, TimeProvider timeProvider, ILogger<WindowsAutostartCollector> logger)
        : this(
            [
                new RunKeyCollector(),
                new StartupFolderCollector(),
                new ServiceCollector(),
                new ScheduledTaskCollector(),
                new WinlogonCollector(),
                new ImageHijackCollector(),
                new AppInitCollector(),
            ],
            signatures,
            timeProvider,
            logger)
    {
    }

    internal WindowsAutostartCollector(
        IReadOnlyList<IAutostartLocationCollector> collectors,
        IFileSignatureInspector signatures,
        TimeProvider timeProvider,
        ILogger<WindowsAutostartCollector> logger)
    {
        ArgumentNullException.ThrowIfNull(collectors);
        ArgumentNullException.ThrowIfNull(signatures);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _collectors = collectors;
        _signatures = signatures;
        _time = timeProvider;
        _logger = logger;
    }

    public async Task<AutostartSnapshot> CollectAsync(CancellationToken cancellationToken)
    {
        var collectedAt = _time.GetUtcNow();
        var errors = new List<AutostartSourceError>();
        var context = new AutostartCollectionContext
        {
            Users = EnumerateUsers(errors),
            SystemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            SystemEnvironment = ReadEnvironment(),
            FileExists = File.Exists,
        };

        // 所有采集器共用一个 30 秒期限
        using var timeout = new CancellationTokenSource(CollectorTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var results = await Task.WhenAll(_collectors.Select(c => RunAsync(c, context, linked.Token, cancellationToken))).ConfigureAwait(false);

        var entries = new List<AutostartEntry>();
        foreach (var result in results)
        {
            entries.AddRange(result.Entries);
            errors.AddRange(result.Errors);
        }

        var signed = await Task.Run(() => AddSignatures(entries, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new AutostartSnapshot(collectedAt, signed, errors);
    }

    private async Task<AutostartSourceResult> RunAsync(
        IAutostartLocationCollector collector,
        AutostartCollectionContext context,
        CancellationToken token,
        CancellationToken callerToken)
    {
        var result = new AutostartSourceResult(_logger);
        try
        {
            // 注册表和 COM 调用是同步阻塞的、不一定响应取消：放到线程池并在超时后放弃等待
            await Task.Run(() => collector.CollectAsync(context, result, token), token).WaitAsync(token).ConfigureAwait(false);
            return result;
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            LogTimedOut(collector.Name, CollectorTimeout.TotalSeconds);
            return Failed(collector, context, TimeoutReason);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 采集器边界：一个采集器失败不影响其他采集器（T1.7 §3）
            LogCollectorFailed(ex, collector.Name);
            return Failed(collector, context, collector.FailureReason);
        }
    }

    // 已放弃的采集器可能仍在写它自己的结果对象：这里返回一个新的结果，只包含错误
    private AutostartSourceResult Failed(IAutostartLocationCollector collector, AutostartCollectionContext context, string reason)
    {
        var result = new AutostartSourceResult(_logger);
        foreach (var (kind, scope) in collector.Locations)
        {
            if (scope == AutostartScope.Machine)
            {
                result.AddError(kind, scope, null, reason);
                continue;
            }

            foreach (var user in context.Users)
            {
                result.AddError(kind, scope, user.Sid, reason);
            }
        }

        return result;
    }

    private List<AutostartEntry> AddSignatures(List<AutostartEntry> entries, CancellationToken cancellationToken)
    {
        var signed = new List<AutostartEntry>(entries.Count);
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ImagePath is not { } path)
            {
                signed.Add(entry);
                continue;
            }

            SignatureInfo signature;
            try
            {
                signature = _signatures.Inspect(path);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                LogSignatureFailed(ex, entry.Kind);
                signature = new SignatureInfo(SignatureStatus.Unknown, null, false);
            }

            signed.Add(entry with { Signature = signature });
        }

        return signed;
    }

    private List<AutostartUser> EnumerateUsers(List<AutostartSourceError> errors)
    {
        try
        {
            return AutostartUsers.Enumerate();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            LogUserEnumerationFailed(ex);
            foreach (var kind in (AutostartKind[])[AutostartKind.RegistryRun, AutostartKind.RegistryRunOnce, AutostartKind.PolicyRun, AutostartKind.StartupFolder, AutostartKind.Winlogon])
            {
                errors.Add(new AutostartSourceError(kind, AutostartScope.User, null, UserEnumerationReason));
            }

            return [];
        }
    }

    // 服务进程（SYSTEM）的环境变量即系统环境变量（ADR-0011 §3.1）
    private static Dictionary<string, string> ReadEnvironment()
    {
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            if (variable.Key is string name && variable.Value is string value)
            {
                variables[name] = value;
            }
        }

        return variables;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Autostart collector {Collector} failed")]
    private partial void LogCollectorFailed(Exception exception, string collector);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Autostart collector {Collector} timed out after {Seconds} seconds")]
    private partial void LogTimedOut(string collector, double seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Enumerating loaded user hives failed")]
    private partial void LogUserEnumerationFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checking the signature of an {Kind} autostart entry failed")]
    private partial void LogSignatureFailed(Exception exception, AutostartKind kind);
}
