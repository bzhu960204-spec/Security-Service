using System.ServiceProcess;

using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>WMI Win32_QuickFixEngineering.InstalledOn 的最大值，以及服务 wuauserv 的启动类型。</summary>
internal sealed class UpdateFactCollector : IFactCollector<UpdateFacts>
{
    private const string UpdateServiceName = "wuauserv";

    public string FailureReason => "无法读取系统更新信息";

    public Task<Fact<UpdateFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        var rows = WmiReader.Query(@"root\CIMV2", "SELECT InstalledOn FROM Win32_QuickFixEngineering", cancellationToken);
        DateTimeOffset? latest = null;
        foreach (var row in rows)
        {
            if (HotfixDates.TryParse(WmiValues.String(row, "InstalledOn"), out var installedOn)
                && (latest is null || installedOn > latest))
            {
                latest = installedOn;
            }
        }

        using var service = new ServiceController(UpdateServiceName);
        return Task.FromResult(Fact<UpdateFacts>.Of(new UpdateFacts
        {
            LastHotfixInstalledOn = latest,
            UpdateServiceStartType = service.StartType.ToString(),
        }));
    }
}
