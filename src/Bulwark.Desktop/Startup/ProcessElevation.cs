using System.Security.Principal;

namespace Bulwark.Desktop.Startup;

internal static class ProcessElevation
{
    /// <summary>UAC 过滤后的令牌中 Administrators 为仅拒绝，所以未提权的管理员账户返回 false。</summary>
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
