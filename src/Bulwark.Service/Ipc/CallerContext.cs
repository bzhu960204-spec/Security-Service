using Bulwark.Ipc;

namespace Bulwark.Service.Ipc;

/// <summary>连接建立时识别出的调用方，不可变（ADR-0003 §3）。</summary>
public sealed record CallerContext
{
    /// <summary>短 GUID，用于日志关联。</summary>
    public required string ConnectionId { get; init; }

    public required PipeChannel Channel { get; init; }

    public required string UserSid { get; init; }

    public required string UserName { get; init; }

    public required bool IsElevatedAdministrator { get; init; }

    public required bool IsLocalSystem { get; init; }

    /// <summary>仅用于日志 / 审计，不参与授权。</summary>
    public required int ProcessId { get; init; }
}
