namespace Bulwark.Core.Compliance.Facts;

public sealed record UpdateFacts
{
    /// <summary>已安装更新记录中最晚的安装时间；没有可解析的记录为 null。</summary>
    public DateTimeOffset? LastHotfixInstalledOn { get; init; }

    /// <summary><c>Automatic</c> / <c>Manual</c> / <c>Disabled</c>。</summary>
    public required string UpdateServiceStartType { get; init; }
}
