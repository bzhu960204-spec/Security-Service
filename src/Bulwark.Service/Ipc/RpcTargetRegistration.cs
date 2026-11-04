using Bulwark.Ipc;

using StreamJsonRpc;

namespace Bulwark.Service.Ipc;

/// <summary>把 RPC 目标注册到连接上；只暴露契约接口的成员，目标类上的其他 public 方法不可远程调用。</summary>
internal static class RpcTargetRegistration
{
    internal static void Register(JsonRpc rpc, IReadOnlyList<RpcTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(rpc);
        ArgumentNullException.ThrowIfNull(targets);

        foreach (var target in targets)
        {
            if (!target.ContractType.IsInterface || !target.ContractType.IsInstanceOfType(target.Target))
            {
                throw new InvalidOperationException($"RPC target {target.Target.GetType().Name} must implement the interface contract {target.ContractType.Name}");
            }

            rpc.AddLocalRpcTarget(
                target.ContractType,
                target.Target,
                new JsonRpcTargetOptions { MethodNameTransform = RpcMethodNames.Transform(target.MethodNamePrefix) });
        }
    }
}
