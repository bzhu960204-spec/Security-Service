namespace Bulwark.Ipc;

/// <summary>线路方法名的唯一转换函数（ADR-0002 §3）；服务端注册目标和客户端生成代理都必须使用它。</summary>
public static class RpcMethodNames
{
    public const string UserPrefix = "user.";
    public const string AdminPrefix = "admin.";

    /// <summary>服务端向客户端发送通知（IClientCallbacks）时使用的前缀（ADR-0009 §4）。</summary>
    public const string ClientPrefix = "client.";

    private const string AsyncSuffix = "Async";

    /// <summary>去掉 Async 后缀 → 首字母小写 → 加前缀。</summary>
    public static Func<string, string> Transform(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);

        return methodName =>
        {
            ArgumentException.ThrowIfNullOrEmpty(methodName);

            var name = methodName.Length > AsyncSuffix.Length && methodName.EndsWith(AsyncSuffix, StringComparison.Ordinal)
                ? methodName[..^AsyncSuffix.Length]
                : methodName;
            return string.Concat(prefix, char.ToLowerInvariant(name[0]).ToString(), name.AsSpan(1));
        };
    }
}
