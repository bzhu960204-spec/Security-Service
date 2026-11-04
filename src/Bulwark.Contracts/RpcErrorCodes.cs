namespace Bulwark.Contracts;

/// <summary>RPC 错误码（ADR-0006 §3）。修改此处必须先修改 ADR。</summary>
public static class RpcErrorCodes
{
    /// <summary>调用方无权执行。</summary>
    public const int AccessDenied = -32001;

    /// <summary>对象不存在。</summary>
    public const int NotFound = -32002;

    /// <summary>参数校验失败（区别于 JSON-RPC 的 -32602 反序列化失败）。</summary>
    public const int InvalidArgument = -32003;

    /// <summary>功能的有效模式为 Disabled。</summary>
    public const int FeatureDisabled = -32004;

    /// <summary>状态冲突，例如同类操作正在进行。</summary>
    public const int Conflict = -32005;

    /// <summary>请求过于频繁。</summary>
    public const int RateLimited = -32006;

    /// <summary>接口版本不一致。</summary>
    public const int VersionMismatch = -32007;

    /// <summary>无法连接服务（客户端 / 桥接器）。</summary>
    public const int ServiceUnavailable = -32010;

    /// <summary>服务端身份校验失败，疑似伪造（客户端 / 桥接器）。</summary>
    public const int ServerIdentityRejected = -32011;

    /// <summary>调用超时（客户端 / 桥接器）。</summary>
    public const int Timeout = -32012;

    /// <summary>桥接器白名单中没有该方法（桥接器）。</summary>
    public const int MethodNotAllowed = -32013;

    /// <summary>其他所有服务端错误。</summary>
    public const int InternalError = -32099;
}
