using Bulwark.Contracts;

namespace Bulwark.Cli.Status;

/// <summary>status 中的管道连通性结果。</summary>
internal sealed record IpcStatus
{
    public required bool Reachable { get; init; }

    /// <summary>中文原因：服务不可用 / 服务端身份校验失败 / 版本不一致 等；成功时为 null。</summary>
    public required string? Error { get; init; }

    public required ServerInfo? ServerInfo { get; init; }
}
