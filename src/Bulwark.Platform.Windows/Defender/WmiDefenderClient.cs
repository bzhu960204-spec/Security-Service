using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;

using Bulwark.Core.Defender;
using Bulwark.Platform.Windows.Compliance;

using Microsoft.Extensions.Logging;

namespace Bulwark.Platform.Windows.Defender;

/// <summary>
/// 通过 WMI（root\Microsoft\Windows\Defender）读取 Defender 状态与威胁记录、发起扫描与病毒库更新（T1.2）。
/// 不启动 PowerShell 或 MpCmdRun（AGENTS.md §4.5）。WMI 调用是同步的：在线程池上运行，取消时调用方立即返回。
/// </summary>
public sealed partial class WmiDefenderClient(ILogger<WmiDefenderClient> logger) : IDefenderClient
{
    public const int MaxThreats = 200;

    internal const string Scope = @"root\Microsoft\Windows\Defender";
    internal static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(10);

    // MSFT_MpScan.Start 的 ScanType（uint8）：Windows 自带的 Defender 模块（MSFT_MpScan.cdxml）中的 MpScan.ScanType 枚举
    private const byte QuickScanType = 1;
    private const byte FullScanType = 2;
    private const byte CustomScanType = 3;

    public Task<DefenderStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        RunAsync(() => ReadStatus(cancellationToken), cancellationToken);

    public Task<IReadOnlyList<DefenderThreat>> GetThreatsAsync(CancellationToken cancellationToken) =>
        RunAsync(() => ReadThreats(cancellationToken), cancellationToken);

    public Task RunScanAsync(DefenderScanKind kind, string? customPath, CancellationToken cancellationToken)
    {
        var scanType = kind switch
        {
            DefenderScanKind.Quick => QuickScanType,
            DefenderScanKind.Full => FullScanType,
            DefenderScanKind.Custom => CustomScanType,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown scan kind."),
        };
        if ((kind == DefenderScanKind.Custom) != (customPath is not null))
        {
            throw new ArgumentException("A custom path is required for, and only allowed with, a custom scan.", nameof(customPath));
        }

        return RunAsync(
            () =>
            {
                InvokeStatic("MSFT_MpScan", "Start", parameters =>
                {
                    parameters["ScanType"] = scanType;
                    if (customPath is not null)
                    {
                        parameters["ScanPath"] = customPath;
                    }
                });
                return true;
            },
            cancellationToken);
    }

    // 不指定 UpdateSource：与 Update-MpSignature 不带参数时相同，由 Defender 按自身配置的来源顺序更新
    public Task RunSignatureUpdateAsync(CancellationToken cancellationToken) =>
        RunAsync(
            () =>
            {
                InvokeStatic("MSFT_MpSignature", "Update", _ => { });
                return true;
            },
            cancellationToken);

    internal static string? DescribeThreatStatus(int? statusId) => statusId switch
    {
        null => null,
        0 => "未知",
        1 => "已检测到",
        2 => "已清除",
        3 => "已隔离",
        4 => "已删除",
        5 => "已允许",
        6 => "已阻止",
        102 => "隔离失败",
        103 => "删除失败",
        104 => "允许失败",
        105 => "已放弃",
        107 => "阻止失败",
        _ => string.Create(CultureInfo.InvariantCulture, $"状态代码 {statusId}"),
    };

    /// <summary>按 ThreatID 关联检测记录与威胁；按检测时间倒序，最多 <see cref="MaxThreats"/> 条。</summary>
    internal static IReadOnlyList<DefenderThreat> Combine(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> detections,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> threats)
    {
        var byId = new Dictionary<long, IReadOnlyDictionary<string, object?>>();
        foreach (var threat in threats)
        {
            if (Long(threat, "ThreatID") is { } id)
            {
                byId[id] = threat;
            }
        }

        var result = new List<DefenderThreat>();
        foreach (var detection in detections)
        {
            if (Long(detection, "ThreatID") is not { } id || WmiValues.DateTime(detection, "InitialDetectionTime") is not { } detectedAt)
            {
                continue;
            }

            var threat = byId.GetValueOrDefault(id);
            result.Add(new DefenderThreat
            {
                ThreatId = id,
                ThreatName = (threat is null ? null : WmiValues.String(threat, "ThreatName")) ?? "未知威胁",
                SeverityId = (threat is null ? null : WmiValues.Int(threat, "SeverityID")) ?? 0,
                DetectedAt = detectedAt,
                ActionTaken = DescribeThreatStatus(WmiValues.Int(detection, "ThreatStatusID")),
                Resources = Resources(detection),
                IsActive = threat is not null && WmiValues.Bool(threat, "IsActive") == true,
            });
        }

        return [.. result.OrderByDescending(t => t.DetectedAt).Take(MaxThreats)];
    }

    private DefenderStatus ReadStatus(CancellationToken cancellationToken)
    {
        IReadOnlyList<IReadOnlyDictionary<string, object?>> statuses;
        try
        {
            statuses = WmiReader.Query(Scope, "SELECT * FROM MSFT_MpComputerStatus", QueryTimeout, cancellationToken);
            if (statuses.Count == 0)
            {
                return DefenderStatus.Unavailable("未找到 Microsoft Defender");
            }

            var status = statuses[0];
            return new DefenderStatus
            {
                Available = true,
                AmRunningMode = WmiValues.String(status, "AMRunningMode"),
                AntivirusEnabled = WmiValues.RequiredBool(status, "AntivirusEnabled"),
                RealTimeProtectionEnabled = WmiValues.RequiredBool(status, "RealTimeProtectionEnabled"),
                BehaviorMonitorEnabled = WmiValues.RequiredBool(status, "BehaviorMonitorEnabled"),
                IsTamperProtected = WmiValues.Bool(status, "IsTamperProtected"),
                EngineVersion = WmiValues.String(status, "AMEngineVersion"),
                SignatureVersion = WmiValues.String(status, "AntivirusSignatureVersion"),
                SignatureLastUpdated = WmiValues.DateTime(status, "AntivirusSignatureLastUpdated"),
                QuickScanEndTime = WmiValues.DateTime(status, "QuickScanEndTime"),
                FullScanEndTime = WmiValues.DateTime(status, "FullScanEndTime"),
            };
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // 没有安装 Defender 是正常情况，监控每分钟读取一次，只记 Debug
            if (ex is ManagementException management && WmiReader.IsMissing(management))
            {
                LogStatusMissing();
            }
            else
            {
                LogStatusUnavailable(ex);
            }

            return DefenderStatus.Unavailable(DescribeReadFailure(ex, "Defender 状态"));
        }
    }

    private IReadOnlyList<DefenderThreat> ReadThreats(CancellationToken cancellationToken)
    {
        try
        {
            var detections = WmiReader.Query(
                Scope,
                "SELECT ThreatID, InitialDetectionTime, Resources, ThreatStatusID FROM MSFT_MpThreatDetection",
                QueryTimeout,
                cancellationToken);
            if (detections.Count == 0)
            {
                return [];
            }

            var threats = WmiReader.Query(Scope, "SELECT ThreatID, ThreatName, SeverityID, IsActive FROM MSFT_MpThreat", QueryTimeout, cancellationToken);
            return Combine(detections, threats);
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            LogThreatsUnavailable(ex);
            return [];
        }
    }

    private static void InvokeStatic(string className, string methodName, Action<ManagementBaseObject> setParameters)
    {
        using var managementClass = new ManagementClass(new ManagementScope(Scope), new ManagementPath(className), null);
        using var parameters = managementClass.GetMethodParameters(methodName);
        setParameters(parameters);
        // 不设超时：扫描可能持续数小时，方法在 Defender 完成后才返回
        using var result = managementClass.InvokeMethod(methodName, parameters, null);
        var returnValue = result?["ReturnValue"];
        var code = returnValue is null ? 0L : Convert.ToInt64(returnValue, CultureInfo.InvariantCulture);
        if (code != 0)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"{className}.{methodName} returned 0x{unchecked((uint)code):X8}"));
        }
    }

    // 取消时调用方立即返回；被放弃的 WMI 调用在后台结束，其异常在这里观察掉，避免未观察的任务异常
    private static Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var task = Task.Run(work, CancellationToken.None);
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return task.WaitAsync(cancellationToken);
    }

    private static bool IsReadFailure(Exception exception) =>
        exception is ManagementException or COMException or UnauthorizedAccessException or InvalidDataException;

    private static string DescribeReadFailure(Exception exception, string what) => exception switch
    {
        ManagementException management when WmiReader.IsMissing(management) => "未找到 Microsoft Defender",
        ManagementException management when WmiReader.IsAccessDenied(management) => $"无权读取 {what}",
        UnauthorizedAccessException => $"无权读取 {what}",
        _ => $"无法读取 {what}",
    };

    private static long? Long(IReadOnlyDictionary<string, object?> values, string name) =>
        values.TryGetValue(name, out var value) && value is IConvertible and not string and not bool
            ? Convert.ToInt64(value, CultureInfo.InvariantCulture)
            : null;

    private static IReadOnlyList<string> Resources(IReadOnlyDictionary<string, object?> detection) =>
        detection.TryGetValue("Resources", out var value) && value is string[] resources
            ? [.. resources.Where(r => !string.IsNullOrEmpty(r)).Take(DefenderThreat.MaxResources)]
            : [];

    [LoggerMessage(Level = LogLevel.Debug, Message = "The Defender WMI namespace or class was not found")]
    private partial void LogStatusMissing();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Defender status is unavailable")]
    private partial void LogStatusUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Defender threat history could not be read; returning an empty list")]
    private partial void LogThreatsUnavailable(Exception exception);
}
