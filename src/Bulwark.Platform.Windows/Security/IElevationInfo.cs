namespace Bulwark.Platform.Windows.Security;

public interface IElevationInfo
{
    /// <summary>当前进程是否以已提权的管理员身份运行。</summary>
    bool IsElevated { get; }
}
