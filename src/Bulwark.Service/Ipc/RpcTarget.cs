namespace Bulwark.Service.Ipc;

/// <param name="Target">注册为 RPC 目标的对象。</param>
/// <param name="MethodNamePrefix">线路方法名前缀，配合 RpcMethodNames.Transform 使用。</param>
public sealed record RpcTarget(object Target, string MethodNamePrefix);
