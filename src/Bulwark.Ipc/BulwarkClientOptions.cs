using Bulwark.Contracts;

namespace Bulwark.Ipc;

public sealed record BulwarkClientOptions
{
    /// <summary>不为 null 时接收服务端推送（ADR-0009 §4）；只暴露 <see cref="IClientCallbacks"/> 的成员。</summary>
    public IClientCallbacks? Callbacks { get; init; }

    public PipeChannel Channel { get; init; } = PipeChannel.User;

    /// <summary>使用 Dev 管道名，并跳过服务端身份校验；二者不能分开配置。</summary>
    public bool Development { get; init; }

    /// <summary>仅测试使用；不改变是否校验服务端身份。</summary>
    public string? PipeNameSuffixOverride { get; init; }

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(3);
}
