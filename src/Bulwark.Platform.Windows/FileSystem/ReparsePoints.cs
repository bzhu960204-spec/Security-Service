namespace Bulwark.Platform.Windows.FileSystem;

/// <summary>不跟随重解析点（符号链接、目录联接）的文件系统辅助方法。</summary>
internal static class ReparsePoints
{
    /// <summary>读取路径本身（不跟随链接）的属性；不存在时返回 null。</summary>
    public static FileAttributes? TryGetAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public static bool IsReparsePoint(FileAttributes attributes) => (attributes & FileAttributes.ReparsePoint) != 0;

    public static bool IsDirectory(FileAttributes attributes) => (attributes & FileAttributes.Directory) != 0;

    /// <summary>只删除链接本身，不枚举、不修改其目标。</summary>
    public static void DeleteLink(string path, FileAttributes attributes)
    {
        if (IsDirectory(attributes))
        {
            // 非递归删除：对目录联接 / 目录符号链接只移除链接
            Directory.Delete(path, recursive: false);
        }
        else
        {
            File.Delete(path);
        }
    }

    /// <summary>列出目录的直接子项。属性来自目录枚举数据，不会打开（或跟随）子项本身。</summary>
    public static List<FileSystemInfo> ListChildren(string directory) =>
        [.. new DirectoryInfo(directory).EnumerateFileSystemInfos("*", new EnumerationOptions
        {
            RecurseSubdirectories = false,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
        })];

    /// <summary>删除目录树；遇到重解析点只删除链接本身。路径不存在时什么也不做。</summary>
    public static void DeleteTree(string path)
    {
        if (TryGetAttributes(path) is not { } attributes)
        {
            return;
        }

        if (IsReparsePoint(attributes))
        {
            DeleteLink(path, attributes);
            return;
        }

        if (!IsDirectory(attributes))
        {
            DeleteFile(path, attributes);
            return;
        }

        foreach (var child in ListChildren(path))
        {
            var childAttributes = child.Attributes;
            if (IsReparsePoint(childAttributes))
            {
                DeleteLink(child.FullName, childAttributes);
            }
            else if (IsDirectory(childAttributes))
            {
                DeleteTree(child.FullName);
            }
            else
            {
                DeleteFile(child.FullName, childAttributes);
            }
        }

        Directory.Delete(path, recursive: false);
    }

    private static void DeleteFile(string path, FileAttributes attributes)
    {
        if ((attributes & FileAttributes.ReadOnly) != 0)
        {
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        }

        File.Delete(path);
    }
}
