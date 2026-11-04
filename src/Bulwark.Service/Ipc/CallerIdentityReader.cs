using System.ComponentModel;
using System.IO.Pipes;
using System.Security;
using System.Security.Principal;

using Bulwark.Ipc;
using Bulwark.Platform.Windows.Ipc;

namespace Bulwark.Service.Ipc;

/// <summary>识别管道客户端的身份（ADR-0003 §3）。</summary>
public static class CallerIdentityReader
{
    static CallerIdentityReader()
    {
        // RunAsClient 期间线程以 Identification 级别的客户端令牌运行，读文件会被拒绝：
        // 此时首次加载的程序集会失败，并且失败结果被运行时缓存，之后整个进程都无法再加载它。
        // 所以先在服务自己的身份下把识别身份要走的代码路径执行一遍。
        WarmUp();
    }

    /// <summary>无法识别、匿名或 Guest 时返回 null（失败即关闭）。</summary>
    public static CallerContext? Read(NamedPipeServerStream pipe, PipeChannel channel)
    {
        ArgumentNullException.ThrowIfNull(pipe);

        var processId = ReadClientProcessId(pipe);

        IdentitySnapshot? snapshot = null;
        try
        {
            // RunAsClient 内只读取令牌中已有的信息；名称解析等需要访问系统资源的事都在返回之后做
            pipe.RunAsClient(() => snapshot = ReadCurrentIdentity(requireClientToken: true));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or SecurityException or Win32Exception or ArgumentException)
        {
            // 无法取得令牌：拒绝。调用方会记录拒绝原因（连接 ID 在此之前尚不存在）
            return null;
        }

        if (snapshot is null)
        {
            return null;
        }

        return new CallerContext
        {
            ConnectionId = ShortId.New(),
            Channel = channel,
            UserSid = snapshot.UserSid,
            UserName = ResolveUserName(snapshot.UserSid),
            IsElevatedAdministrator = snapshot.IsElevatedAdministrator,
            IsLocalSystem = snapshot.IsLocalSystem,
            ProcessId = processId,
        };
    }

    internal static IdentitySnapshot? ReadCurrentIdentity(bool requireClientToken)
    {
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);

        // 无条件读取，让预热也覆盖这个属性
        var level = identity.ImpersonationLevel;

        // None 表示读到的是进程令牌而不是客户端令牌；Production 中那是 SYSTEM，绝不能当成调用方
        if (requireClientToken && level == TokenImpersonationLevel.None)
        {
            return null;
        }

        if (identity.IsAnonymous || identity.IsGuest || identity.User is null)
        {
            return null;
        }

        // IsInRole 只认“已启用”的组：UAC 过滤后的令牌中 Administrators 为仅拒绝，返回 false
        var isElevatedAdministrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        return new IdentitySnapshot(identity.User.Value, identity.IsSystem, isElevatedAdministrator);
    }

    // 名称只用于日志和显示，解析失败时退回 SID，不影响鉴权
    private static string ResolveUserName(string userSid)
    {
        try
        {
            return new SecurityIdentifier(userSid).Translate(typeof(NTAccount)).Value;
        }
        catch (Exception ex) when (ex is IdentityNotMappedException or SystemException)
        {
            return userSid;
        }
    }

    private static void WarmUp()
    {
        try
        {
            var snapshot = ReadCurrentIdentity(requireClientToken: false);
            if (snapshot is not null)
            {
                _ = ResolveUserName(snapshot.UserSid);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or SecurityException or ArgumentException or Win32Exception)
        {
            // 预热失败只是失去上面所说的保护；真正的识别仍然是失败即关闭
        }
    }

    // PID 只用于日志；取不到不影响鉴权
    private static int ReadClientProcessId(NamedPipeServerStream pipe)
    {
        try
        {
            return NamedPipeInterop.GetClientProcessId(pipe.SafePipeHandle);
        }
        catch (Win32Exception)
        {
            return 0;
        }
    }

    internal sealed record IdentitySnapshot(string UserSid, bool IsLocalSystem, bool IsElevatedAdministrator);
}
