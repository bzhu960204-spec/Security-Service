using System.Security.Principal;

namespace Bulwark.Service.Autostart;

/// <summary>SID → “域\用户名”。无法解析（已删除的账户、无法联系域控制器等）时返回 SID 本身。</summary>
internal static class AccountNames
{
    public static string Resolve(string sid)
    {
        try
        {
            return new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
        }
        // IdentityNotMappedException、格式错误的 SID（ArgumentException）以及信任关系失败（SystemException）都是 SystemException
        catch (SystemException)
        {
            return sid;
        }
    }
}
