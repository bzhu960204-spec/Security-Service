using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Security;
using System.Security.Cryptography;
using System.ServiceProcess;

using Bulwark.Core.Activity;
using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.Autostart;
using Bulwark.Platform.Windows.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Activity;

/// <summary>
/// 只读检测 Sysmon（ADR-0012 §1）：服务是否存在、二进制是否为微软签名、服务是否运行、
/// 最新配置变更事件（ID 16）的 ConfigurationFileHash 是否等于推荐配置文件的 SHA-256。不执行 Sysmon，不改动任何东西。
/// </summary>
public sealed partial class SysmonDetector(
    IFileSignatureInspector signatures,
    string recommendedConfigPath,
    ILogger<SysmonDetector> logger) : ISysmonDetector
{
    public const string LogName = "Microsoft-Windows-Sysmon/Operational";
    public const string RecommendedConfigFileName = "bulwark-sysmon.xml";

    internal const string ConfigChangedQuery = "*[System[EventID=16]]";

    // M1 不支持安装时改名的 Sysmon
    internal static readonly IReadOnlyList<string> ServiceNames = ["Sysmon64", "Sysmon"];

    private const string ServicesPath = @"SYSTEM\CurrentControlSet\Services";

    /// <summary>Production：%ProgramFiles%\Bulwark\sysmon\；Development：输出目录的 sysmon\（由构建从 assets/sysmon 复制）。</summary>
    public static string GetRecommendedConfigPath(bool isDevelopment) => Path.Combine(
        isDevelopment ? AppContext.BaseDirectory : BulwarkServiceInfo.InstallDirectory,
        "sysmon",
        RecommendedConfigFileName);

    public Task<SysmonStatus> DetectAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Detect(cancellationToken), cancellationToken);

    /// <summary>
    /// 比较事件 16 的 ConfigurationFileHash（形如 SHA256=...，可能还有其他算法，以逗号分隔）与推荐配置的 SHA-256，不区分大小写。
    /// 任一方缺失 → Unknown。
    /// </summary>
    internal static SysmonConfigState CompareConfig(string? configurationFileHash, string? recommendedSha256)
    {
        if (string.IsNullOrWhiteSpace(configurationFileHash) || string.IsNullOrEmpty(recommendedSha256))
        {
            return SysmonConfigState.Unknown;
        }

        return ParseSha256(configurationFileHash) is { } actual
            && string.Equals(actual, recommendedSha256, StringComparison.OrdinalIgnoreCase)
                ? SysmonConfigState.Recommended
                : SysmonConfigState.Other;
    }

    internal static string? ParseSha256(string configurationFileHash)
    {
        const string prefix = "SHA256=";
        foreach (var part in configurationFileHash.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return part[prefix.Length..];
            }
        }

        return null;
    }

    private SysmonStatus Detect(CancellationToken cancellationToken)
    {
        if (FindService() is not { } service)
        {
            return new SysmonStatus(SysmonState.NotInstalled, null, null, SysmonConfigState.Unknown, recommendedConfigPath);
        }

        using (service)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var binary = ReadBinaryPath(service.ServiceName);
            var version = ReadVersion(binary);
            if (binary is null || !signatures.Inspect(binary).IsMicrosoft)
            {
                return new SysmonStatus(SysmonState.Untrusted, version, binary, SysmonConfigState.Unknown, recommendedConfigPath);
            }

            var state = IsRunning(service) ? SysmonState.Running : SysmonState.Stopped;
            cancellationToken.ThrowIfCancellationRequested();
            var config = CompareConfig(ReadLatestConfigurationHash(), ComputeRecommendedSha256());
            return new SysmonStatus(state, version, binary, config, recommendedConfigPath);
        }
    }

    private static ServiceController? FindService()
    {
        var services = ServiceController.GetServices();
        ServiceController? found = null;
        foreach (var name in ServiceNames)
        {
            found = services.FirstOrDefault(s => string.Equals(s.ServiceName, name, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                break;
            }
        }

        foreach (var service in services)
        {
            if (!ReferenceEquals(service, found))
            {
                service.Dispose();
            }
        }

        return found;
    }

    private static bool IsRunning(ServiceController service)
    {
        try
        {
            return service.Status == ServiceControllerStatus.Running;
        }
        // 检测过程中服务被删除或无法查询：按“未运行”处理
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private string? ReadBinaryPath(string serviceName)
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.OpenSubKey($@"{ServicesPath}\{serviceName}", writable: false);
            if (key is null || RegistryLocations.GetRawString(key, "ImagePath") is not { } raw)
            {
                return null;
            }

            var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var expanded = ServiceImage.NormalizeNtPath(Environment.ExpandEnvironmentVariables(raw), systemRoot);
            return CommandLineImage.Resolve(expanded, File.Exists, systemRoot).Path;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            LogBinaryPathUnreadable(ex, serviceName);
            return null;
        }
    }

    private static string? ReadVersion(string? binary)
    {
        if (binary is null || !File.Exists(binary))
        {
            return null;
        }

        try
        {
            return FileVersionInfo.GetVersionInfo(binary).FileVersion;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private string? ReadLatestConfigurationHash()
    {
        try
        {
            var query = new EventLogQuery(LogName, PathType.LogName, ConfigChangedQuery) { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            using var selector = new EventLogPropertySelector(["Event/EventData/Data[@Name='ConfigurationFileHash']"]);
            using var record = reader.ReadEvent();
            if (record is not EventLogRecord logRecord)
            {
                return null;
            }

            var values = logRecord.GetPropertyValues(selector);
            return values.Count > 0 ? values[0] as string : null;
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            LogConfigUnreadable(ex);
            return null;
        }
    }

    private string? ComputeRecommendedSha256()
    {
        try
        {
            using var stream = File.OpenRead(recommendedConfigPath);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogRecommendedConfigUnreadable(ex, recommendedConfigPath);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The image path of service {ServiceName} could not be read")]
    private partial void LogBinaryPathUnreadable(Exception exception, string serviceName);

    [LoggerMessage(Level = LogLevel.Information, Message = "The Sysmon configuration change events could not be read")]
    private partial void LogConfigUnreadable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The recommended Sysmon configuration {Path} could not be read")]
    private partial void LogRecommendedConfigUnreadable(Exception exception, string path);
}
