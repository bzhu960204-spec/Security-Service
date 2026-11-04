using Bulwark.Contracts;

using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Bulwark.Ipc;

/// <summary>客户端 JsonRpc：把服务端错误的 data 反序列化为 <see cref="RpcErrorData"/>，以取得关联 ID。</summary>
internal sealed class BulwarkClientRpc(IJsonRpcMessageHandler messageHandler) : JsonRpc(messageHandler)
{
    protected override Type? GetErrorDetailsDataType(JsonRpcError error) => typeof(RpcErrorData);
}
