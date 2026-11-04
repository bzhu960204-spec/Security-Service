namespace Bulwark.Service.Ipc;

/// <param name="Target">注册为 RPC 目标的对象。</param>
/// <param name="ContractType">只暴露这个契约接口的成员；目标类上的其他 public 方法不会被远程调用。</param>
/// <param name="MethodNamePrefix">线路方法名前缀，配合 RpcMethodNames.Transform 使用。</param>
public sealed record RpcTarget(object Target, Type ContractType, string MethodNamePrefix);
