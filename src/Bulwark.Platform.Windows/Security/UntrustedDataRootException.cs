namespace Bulwark.Platform.Windows.Security;

/// <summary>
/// 数据根目录已经存在但不受信任（可能被其他用户抢先创建），安装程序拒绝接管（ADR-0005 §2）。
/// 继承 <see cref="IOException"/>：调用方按文件系统错误处理即可。
/// </summary>
public sealed class UntrustedDataRootException : IOException
{
    public UntrustedDataRootException(string message)
        : base(message)
    {
    }

    public UntrustedDataRootException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
