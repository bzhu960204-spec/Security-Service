namespace Bulwark.Core.Compliance.Facts;

public sealed record DefenderFacts
{
    /// <summary><c>Normal</c> / <c>Passive Mode</c> / <c>EDR Block Mode</c> / <c>SxS Passive Mode</c>。</summary>
    public string? AmRunningMode { get; init; }

    public required bool AntivirusEnabled { get; init; }

    public required bool RealTimeProtectionEnabled { get; init; }

    public required bool BehaviorMonitorEnabled { get; init; }

    public required bool IoavProtectionEnabled { get; init; }

    public required bool OnAccessProtectionEnabled { get; init; }

    /// <summary>旧版本 Defender 没有该属性时为 null。</summary>
    public bool? IsTamperProtected { get; init; }

    /// <summary>UTC。</summary>
    public DateTimeOffset? SignatureLastUpdated { get; init; }

    /// <summary>UTC；从未扫描为 null。</summary>
    public DateTimeOffset? QuickScanEndTime { get; init; }

    /// <summary>0 关闭 / 1 开启 / 2 审计。</summary>
    public int? PuaProtection { get; init; }

    /// <summary>0 关闭，其他为开启。</summary>
    public int? MapsReporting { get; init; }
}
