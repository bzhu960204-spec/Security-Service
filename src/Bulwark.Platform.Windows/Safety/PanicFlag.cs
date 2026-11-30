using System.Globalization;
using System.Text;

using Bulwark.Core.Safety;
using Bulwark.Platform.Windows.FileSystem;

namespace Bulwark.Platform.Windows.Safety;

/// <summary>紧急开关标记 <c>&lt;machineConfigDirectory&gt;\panic.flag</c>（ADR-0004 §2 来源 5）。</summary>
public sealed class PanicFlag : IPanicFlagStore
{
    public const string FileName = "panic.flag";

    private readonly string _directory;
    private readonly string _path;

    public PanicFlag(string machineConfigDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(machineConfigDirectory);
        _directory = Path.GetFullPath(machineConfigDirectory);
        _path = Path.Combine(_directory, FileName);
    }

    /// <summary>
    /// 不做信任检查：只要存在（包括链接）就生效，降低上限不需要信任。
    /// 无法确认（例如无权读取 config 目录）时按存在处理：不确定时不改系统（ADR-0006 §1）。
    /// </summary>
    public bool Exists() => !TrustedPathInspector.TryProbe(_path, out var attributes) || attributes is not null;

    /// <summary>
    /// 只新建，不覆盖：服务以 SYSTEM 运行，覆盖一个可能被预先替换成链接的文件等于任意写。
    /// 标记已存在时目的已经达到，直接返回。目录或其上一级是重解析点时拒绝写入。
    /// </summary>
    public void Write(string? reason, DateTimeOffset at)
    {
        // 不能用 Exists()：无法确认时它按“存在”处理，这里会变成静默不写
        if (ReparsePoints.TryGetAttributes(_path) is not null)
        {
            return;
        }

        foreach (var directory in new[] { _directory, Path.GetDirectoryName(_directory) })
        {
            if (directory is not null && ReparsePoints.TryGetAttributes(directory) is { } attributes && ReparsePoints.IsReparsePoint(attributes))
            {
                throw new IOException("Refusing to write the panic flag through a reparse point.");
            }
        }

        var content = string.Create(
            CultureInfo.InvariantCulture,
            $"{at.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}{Environment.NewLine}{reason ?? string.Empty}{Environment.NewLine}");
        using var stream = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(Encoding.UTF8.GetBytes(content));
    }

    public void Clear()
    {
        if (ReparsePoints.TryGetAttributes(_path) is { } attributes)
        {
            // 链接只删除链接本身
            ReparsePoints.DeleteLink(_path, attributes);
        }
    }
}
