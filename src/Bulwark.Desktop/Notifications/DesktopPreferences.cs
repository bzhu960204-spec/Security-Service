namespace Bulwark.Desktop.Notifications;

/// <summary>
/// Desktop 本地设置（桥接方法 shell.getPreferences / shell.setPreferences 的参数与结果）。
/// 只有这一个字段；桥接器拒绝多余字段。
/// </summary>
public sealed record DesktopPreferences
{
    public static DesktopPreferences Default { get; } = new() { NotificationsEnabled = true };

    public required bool NotificationsEnabled { get; init; }
}
