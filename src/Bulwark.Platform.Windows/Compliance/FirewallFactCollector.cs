using System.Globalization;

using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>WMI root\StandardCimv2：MSFT_NetFirewallProfile。</summary>
internal sealed class FirewallFactCollector : IFactCollector<FirewallFacts>
{
    private const string Scope = @"root\StandardCimv2";

    public string FailureReason => "无法读取防火墙状态";

    public Task<Fact<FirewallFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        var rows = WmiReader.Query(Scope, "SELECT Name, Enabled, DefaultInboundAction FROM MSFT_NetFirewallProfile", cancellationToken);
        var profiles = rows
            .Select(row => new FirewallProfileFact(
                WmiValues.String(row, "Name") ?? throw new InvalidDataException("Firewall profile without a name."),
                // 1 开、0 关、2 未配置（Windows 默认开）
                (WmiValues.Int(row, "Enabled") ?? throw new InvalidDataException("Firewall profile without Enabled.")) != 0,
                DescribeAction(WmiValues.Int(row, "DefaultInboundAction"))))
            .ToList();
        return Task.FromResult(Fact<FirewallFacts>.Of(new FirewallFacts { Profiles = profiles }));
    }

    internal static string? DescribeAction(int? action) => action switch
    {
        null => null,
        0 => "NotConfigured",
        2 => "Allow",
        4 => "Block",
        _ => action.Value.ToString(CultureInfo.InvariantCulture),
    };
}
