namespace Bulwark.Desktop.Notifications;

/// <summary>读写 Desktop 本地设置文件（%LOCALAPPDATA%\Bulwark\desktop.json），不经过服务。</summary>
public interface IDesktopPreferencesStore
{
    /// <summary>文件不存在或已损坏时返回默认值。</summary>
    Task<DesktopPreferences> GetAsync(CancellationToken cancellationToken);

    Task SetAsync(DesktopPreferences preferences, CancellationToken cancellationToken);
}
