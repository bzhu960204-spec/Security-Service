using System.Management;

using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>WMI root\Microsoft\Windows\Defender：MSFT_MpComputerStatus 与 MSFT_MpPreference。</summary>
internal sealed class DefenderFactCollector : IFactCollector<DefenderFacts>
{
    private const string Scope = @"root\Microsoft\Windows\Defender";
    private const string NotFoundReason = "未找到 Microsoft Defender";

    public string FailureReason => "无法读取 Defender 状态";

    public Task<Fact<DefenderFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<IReadOnlyDictionary<string, object?>> statuses;
        try
        {
            statuses = WmiReader.Query(Scope, "SELECT * FROM MSFT_MpComputerStatus", cancellationToken);
        }
        catch (ManagementException ex) when (WmiReader.IsMissing(ex))
        {
            return Task.FromResult(Fact<DefenderFacts>.Unavailable(NotFoundReason));
        }

        if (statuses.Count == 0)
        {
            return Task.FromResult(Fact<DefenderFacts>.Unavailable(NotFoundReason));
        }

        var status = statuses[0];
        var preference = ReadPreference(cancellationToken);
        return Task.FromResult(Fact<DefenderFacts>.Of(new DefenderFacts
        {
            AmRunningMode = WmiValues.String(status, "AMRunningMode"),
            AntivirusEnabled = WmiValues.RequiredBool(status, "AntivirusEnabled"),
            RealTimeProtectionEnabled = WmiValues.RequiredBool(status, "RealTimeProtectionEnabled"),
            BehaviorMonitorEnabled = WmiValues.RequiredBool(status, "BehaviorMonitorEnabled"),
            IoavProtectionEnabled = WmiValues.RequiredBool(status, "IoavProtectionEnabled"),
            OnAccessProtectionEnabled = WmiValues.RequiredBool(status, "OnAccessProtectionEnabled"),
            IsTamperProtected = WmiValues.Bool(status, "IsTamperProtected"),
            SignatureLastUpdated = WmiValues.DateTime(status, "AntivirusSignatureLastUpdated"),
            QuickScanEndTime = WmiValues.DateTime(status, "QuickScanEndTime"),
            PuaProtection = WmiValues.Int(preference, "PUAProtection"),
            MapsReporting = WmiValues.Int(preference, "MAPSReporting"),
        }));
    }

    // 偏好设置读不到时只让对应字段为 null（规则按 Unknown 处理），不影响整组
    private static IReadOnlyDictionary<string, object?> ReadPreference(CancellationToken cancellationToken)
    {
        try
        {
            var preferences = WmiReader.Query(Scope, "SELECT PUAProtection, MAPSReporting FROM MSFT_MpPreference", cancellationToken);
            return preferences.Count > 0 ? preferences[0] : new Dictionary<string, object?>();
        }
        catch (ManagementException)
        {
            return new Dictionary<string, object?>();
        }
    }
}
