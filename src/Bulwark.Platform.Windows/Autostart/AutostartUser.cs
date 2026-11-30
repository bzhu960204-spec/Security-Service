namespace Bulwark.Platform.Windows.Autostart;

/// <summary>已加载配置单元的用户。ProfilePath 来自 ProfileList；读不到为 null。</summary>
internal sealed record AutostartUser(string Sid, string? ProfilePath);
