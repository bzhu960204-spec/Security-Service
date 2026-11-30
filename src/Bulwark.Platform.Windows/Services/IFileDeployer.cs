namespace Bulwark.Platform.Windows.Services;

/// <summary>部署和删除安装目录中的文件（需要已提权）。不跟随重解析点。</summary>
public interface IFileDeployer
{
    /// <summary>把 <paramref name="sourceDirectory"/> 中的普通文件和子目录复制到 <paramref name="targetDirectory"/>。</summary>
    Task DeployAsync(string sourceDirectory, string targetDirectory, CancellationToken cancellationToken);

    /// <summary>删除目录树；遇到重解析点只删除链接本身。不存在时什么也不做。</summary>
    Task DeleteDirectoryAsync(string path, CancellationToken cancellationToken);
}
