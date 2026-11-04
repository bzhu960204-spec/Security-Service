namespace Bulwark.Contracts;

public sealed record CallerInfo
{
    public required string UserName { get; init; }

    public required string UserSid { get; init; }

    public required bool IsElevatedAdministrator { get; init; }

    public required bool IsLocalSystem { get; init; }

    public required int ProcessId { get; init; }

    /// <summary>"User" / "Admin"。</summary>
    public required string Channel { get; init; }
}
