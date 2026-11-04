using Bulwark.Contracts;

using StreamJsonRpc;

namespace Bulwark.Service.Ipc;

/// <summary>服务端主动返回的错误（ADR-0006 §3）。消息是面向用户的中文短句，不含路径、SID、堆栈等内部信息。</summary>
public static class RpcErrors
{
    public static LocalRpcException AccessDenied() => Create(RpcErrorCodes.AccessDenied, "拒绝访问：此操作需要管理员权限。");

    public static LocalRpcException NotFound(string message) => Create(RpcErrorCodes.NotFound, message);

    public static LocalRpcException InvalidArgument(string message) => Create(RpcErrorCodes.InvalidArgument, message);

    public static LocalRpcException FeatureDisabled(string message) => Create(RpcErrorCodes.FeatureDisabled, message);

    public static LocalRpcException Conflict(string message) => Create(RpcErrorCodes.Conflict, message);

    public static LocalRpcException RateLimited() => Create(RpcErrorCodes.RateLimited, "请求过于频繁，请稍后再试。");

    public static LocalRpcException VersionMismatch(string message) => Create(RpcErrorCodes.VersionMismatch, message);

    internal static LocalRpcException Create(int code, string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(message);

        // 关联 ID 在这里先生成一个；通过 RPC 返回时由 BulwarkJsonRpc 替换为该次调用的关联 ID
        return new LocalRpcException(message)
        {
            ErrorCode = code,
            ErrorData = new RpcErrorData(ShortId.New()),
        };
    }
}
