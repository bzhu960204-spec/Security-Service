namespace Bulwark.Desktop.AdminCommands;

/// <summary>系统文件夹选择对话框。自定义扫描路径只能来自这里，不能来自网页（ADR-0009 §5.2）。</summary>
public interface IFolderPicker
{
    /// <summary>返回所选文件夹的路径；用户取消时返回 null。</summary>
    Task<string?> PickFolderAsync(CancellationToken cancellationToken);
}
