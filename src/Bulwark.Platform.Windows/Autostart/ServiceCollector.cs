using System.Security;

using Bulwark.Core.Autostart;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>
/// 服务与驱动（ADR-0011 §2.1）：HKLM\SYSTEM\CurrentControlSet\Services\*，Start ∈ {0, 1, 2}。
/// Type 含 0x10 / 0x20 → Service；含 0x1 / 0x2 → Driver。
/// </summary>
internal sealed class ServiceCollector : IAutostartLocationCollector
{
    internal const string PartialReason = "部分服务的注册表项无法读取";

    private const string ServicesPath = @"SYSTEM\CurrentControlSet\Services";
    private const int DisabledStart = 4;

    public string Name => "services";

    public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } =
    [
        (AutostartKind.Service, AutostartScope.Machine),
        (AutostartKind.Driver, AutostartScope.Machine),
    ];

    public string FailureReason => "无法读取服务列表";

    /// <summary>不属于 M1 清单的类型或启动方式 → null。</summary>
    internal static AutostartKind? Classify(int? type, int? start)
    {
        if (type is not { } t || start is not (0 or 1 or 2))
        {
            return null;
        }

        if ((t & 0x30) != 0)
        {
            return AutostartKind.Service;
        }

        return (t & 0x3) != 0 ? AutostartKind.Driver : null;
    }

    internal static string DescribeStart(int start, bool delayed, bool hostedBySvchost)
    {
        var text = start switch
        {
            0 => "启动类型：引导",
            1 => "启动类型：系统",
            _ => delayed ? "启动类型：自动（延迟启动）" : "启动类型：自动",
        };
        return hostedBySvchost ? text + "；由 svchost 加载" : text;
    }

    public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        Collect(context, result, cancellationToken);
        return Task.CompletedTask;
    }

    private void Collect(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken)
    {
        var partial = false;
        result.Read([AutostartKind.Service, AutostartKind.Driver], AutostartScope.Machine, null, FailureReason, entries =>
        {
            using var hklm = RegistryLocations.LocalMachine(RegistryView.Registry64);
            using var services = hklm.OpenSubKey(ServicesPath, writable: false)
                ?? throw new InvalidOperationException("The services key is missing.");
            foreach (var name in services.GetSubKeyNames())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    using var key = services.OpenSubKey(name, writable: false);
                    if (key is not null && Read(context, key, name) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }
                catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
                {
                    // 以普通用户运行时少数服务的键不可读：照常返回其他服务，但整个位置记为部分失败，比较时不使用（ADR-0011 §2.3）
                    partial = true;
                }
            }
        });

        if (partial)
        {
            result.AddError(AutostartKind.Service, AutostartScope.Machine, null, PartialReason);
            result.AddError(AutostartKind.Driver, AutostartScope.Machine, null, PartialReason);
        }
    }

    private static AutostartEntry? Read(AutostartCollectionContext context, RegistryKey key, string name)
    {
        var start = key.GetValue("Start") as int?;
        if (Classify(key.GetValue("Type") as int?, start) is not { } kind || start is not { } startValue)
        {
            return null;
        }

        var rawImagePath = RegistryLocations.GetRawString(key, "ImagePath");
        string? rawServiceDll = null;
        if (kind == AutostartKind.Service)
        {
            using var parameters = key.OpenSubKey("Parameters", writable: false);
            rawServiceDll = (parameters is null ? null : RegistryLocations.GetRawString(parameters, "ServiceDll"))
                ?? RegistryLocations.GetRawString(key, "ServiceDll");
        }

        var image = ServiceImage.Resolve(
            rawImagePath, rawServiceDll, kind == AutostartKind.Driver, name, context.MachineExpander, context.FileExists, context.SystemRoot);
        var delayed = key.GetValue("DelayedAutostart") is int delayedValue && delayedValue != 0;
        var detail = DescribeStart(startValue, delayed, image.HostedBySvchost);
        if (image.HostedBySvchost && image.Image is null)
        {
            detail += "（未找到 ServiceDll）";
        }

        return AutostartSourceResult.Entry(
            kind,
            AutostartScope.Machine,
            null,
            $@"HKLM\{ServicesPath}\{name}",
            name,
            rawImagePath ?? string.Empty,
            image.Image,
            enabled: startValue != DisabledStart,
            detail);
    }
}
