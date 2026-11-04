using Bulwark.Contracts;
using Bulwark.Ipc;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Ipc;

/// <summary>决定一个连接上注册哪些 RPC 目标；用户管道永远不包含管理员目标（ADR-0003 §4）。</summary>
public static class RpcTargetComposer
{
    public static IReadOnlyList<RpcTarget> Compose(CallerContext caller, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(services);

        switch (caller.Channel)
        {
            case PipeChannel.User:
                return [CreateUserTarget(caller, services)];

            case PipeChannel.Admin:
                var admin = CallerAuthorization.AuthorizeAdmin(caller);
                return
                [
                    CreateUserTarget(caller, services),
                    new RpcTarget(ActivatorUtilities.CreateInstance<AdminApiTarget>(services, admin), typeof(IAdminApi), RpcMethodNames.AdminPrefix),
                ];

            default:
                throw new ArgumentOutOfRangeException(nameof(caller), caller.Channel, "Unknown pipe channel");
        }
    }

    private static RpcTarget CreateUserTarget(CallerContext caller, IServiceProvider services) =>
        new(ActivatorUtilities.CreateInstance<UserApiTarget>(services, caller), typeof(IUserApi), RpcMethodNames.UserPrefix);
}
