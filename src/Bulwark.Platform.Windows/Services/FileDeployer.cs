using Bulwark.Platform.Windows.FileSystem;

namespace Bulwark.Platform.Windows.Services;

public sealed class FileDeployer : IFileDeployer
{
    public Task DeployAsync(string sourceDirectory, string targetDirectory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);

        var source = Path.GetFullPath(sourceDirectory);
        var target = Path.GetFullPath(targetDirectory);
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException($"Source directory not found: {source}");
        }

        var pending = new Stack<(string Source, string Target)>();
        pending.Push((source, target));
        while (pending.TryPop(out var pair))
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureTargetDirectory(pair.Target);
            foreach (var child in ReparsePoints.ListChildren(pair.Source))
            {
                var attributes = child.Attributes;
                // 不跟随源目录中的重解析点：发布目录中不应出现链接
                if (ReparsePoints.IsReparsePoint(attributes))
                {
                    continue;
                }

                var childTarget = Path.Combine(pair.Target, child.Name);
                if (ReparsePoints.IsDirectory(attributes))
                {
                    pending.Push((child.FullName, childTarget));
                }
                else
                {
                    RejectReparsePoint(childTarget);
                    File.Copy(child.FullName, childTarget, overwrite: true);
                }
            }
        }

        return Task.CompletedTask;
    }

    public Task DeleteDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        ReparsePoints.DeleteTree(Path.GetFullPath(path));
        return Task.CompletedTask;
    }

    private static void EnsureTargetDirectory(string path)
    {
        RejectReparsePoint(path);
        Directory.CreateDirectory(path);
    }

    private static void RejectReparsePoint(string path)
    {
        if (ReparsePoints.TryGetAttributes(path) is { } attributes && ReparsePoints.IsReparsePoint(attributes))
        {
            throw new IOException($"Refusing to write through a reparse point: {path}");
        }
    }
}
