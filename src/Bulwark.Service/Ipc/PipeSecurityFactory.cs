using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

using Bulwark.Ipc;

namespace Bulwark.Service.Ipc;

/// <summary>按 ADR-0003 §2 的表格生成管道 ACL（第一道防线，由操作系统强制）。</summary>
public static class PipeSecurityFactory
{
    // 不含 CreateNewInstance，防止别人给同名管道再挂一个服务端实例。
    // （.NET 会给每条 Allow 规则自动加上 Synchronize，客户端打开管道需要它。）
    private const PipeAccessRights ClientReadWrite = PipeAccessRights.ReadWrite & ~PipeAccessRights.CreateNewInstance;

    /// <param name="serviceIdentity">服务自身的身份：Production 中为 SYSTEM，Development 中为当前用户。</param>
    public static PipeSecurity Create(PipeChannel channel, bool development, SecurityIdentifier serviceIdentity)
    {
        ArgumentNullException.ThrowIfNull(serviceIdentity);
        if (!development && !serviceIdentity.IsWellKnown(WellKnownSidType.LocalSystemSid))
        {
            throw new ArgumentException("In production the pipe must be owned by LocalSystem.", nameof(serviceIdentity));
        }

        var security = new PipeSecurity();
        var network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var authenticatedUsers = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);

        security.AddAccessRule(new PipeAccessRule(network, PipeAccessRights.FullControl, AccessControlType.Deny));

        switch (channel)
        {
            case PipeChannel.User:
                security.AddAccessRule(new PipeAccessRule(serviceIdentity, PipeAccessRights.FullControl, AccessControlType.Allow));
                if (!development)
                {
                    security.AddAccessRule(new PipeAccessRule(administrators, ClientReadWrite, AccessControlType.Allow));
                }

                security.AddAccessRule(new PipeAccessRule(authenticatedUsers, ClientReadWrite, AccessControlType.Allow));
                break;

            case PipeChannel.Admin:
                // Development 中服务进程（当前用户）只拿 CreateNewInstance：能创建后续实例，但未提权时无法以客户端身份打开
                security.AddAccessRule(new PipeAccessRule(
                    serviceIdentity,
                    development ? PipeAccessRights.CreateNewInstance : PipeAccessRights.FullControl,
                    AccessControlType.Allow));
                security.AddAccessRule(new PipeAccessRule(administrators, ClientReadWrite, AccessControlType.Allow));
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unknown pipe channel");
        }

        return security;
    }
}
