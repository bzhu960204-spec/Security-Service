namespace Bulwark.Core.Compliance.Facts;

public sealed record AccountFacts
{
    /// <summary>“域\名称”；无人登录为 null。</summary>
    public string? ConsoleUserName { get; init; }

    /// <summary>控制台用户是否直接属于本地 Administrators 组；无人登录为 null。</summary>
    public bool? ConsoleUserIsAdministrator { get; init; }

    public required int AdministratorMemberCount { get; init; }

    public required bool BuiltinAdministratorEnabled { get; init; }

    public required bool GuestEnabled { get; init; }
}
