namespace Bulwark.Platform.Windows.Security;

/// <summary>创建并加固数据根目录（ADR-0005 §2，需要已提权）。</summary>
public interface IDataRootProvisioner
{
    /// <summary>创建并加固 <paramref name="rootPath"/> 及 config、data、logs、backup 子目录。</summary>
    /// <returns>根目录是否由本次调用新建（之前不存在，或者原来是一个重解析点）。</returns>
    /// <exception cref="UntrustedDataRootException">根目录已经存在但不受信任，拒绝接管；没有做任何改动。</exception>
    Task<bool> ProvisionAsync(string rootPath, CancellationToken cancellationToken);
}
