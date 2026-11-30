namespace Bulwark.Platform.Windows.Safety;

/// <summary>数据根目录是否受信任（ADR-0005 §2）。只检查，不创建任何目录、不打开任何文件。</summary>
public static class DataRootTrustCheck
{
    public static IReadOnlyList<string> SubdirectoryNames { get; } = ["data", "logs", "backup", "config"];

    public static TrustResult Check(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var root = Path.GetFullPath(dataRoot);

        // Production 服务的数据根应由 bulwark-cli install 创建并加固；不存在同样按不受信任处理
        var result = TrustedPathInspector.InspectEntry(root, expectDirectory: true);
        if (!result.IsTrusted)
        {
            return result;
        }

        foreach (var name in SubdirectoryNames)
        {
            var path = Path.Combine(root, name);
            if (!Path.Exists(path) && !IsDanglingLink(path))
            {
                continue;
            }

            result = TrustedPathInspector.InspectEntry(path, expectDirectory: true);
            if (!result.IsTrusted)
            {
                return result;
            }
        }

        return TrustResult.Trusted;
    }

    // Path.Exists 对目标不存在的链接返回 false；链接本身仍然存在，必须检查
    private static bool IsDanglingLink(string path) =>
        FileSystem.ReparsePoints.TryGetAttributes(path) is not null;
}
