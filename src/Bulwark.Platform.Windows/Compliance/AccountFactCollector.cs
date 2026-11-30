using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>
/// WMI：Win32_ComputerSystem.UserName、本地 Administrators 组（按 SID S-1-5-32-544 查找，组名随系统语言变化）的直接成员、
/// 内置 Administrator（-500）与 Guest（-501）是否启用。
/// </summary>
internal sealed class AccountFactCollector : IFactCollector<AccountFacts>
{
    private const string Scope = @"root\CIMV2";
    private const string AdministratorsSid = "S-1-5-32-544";

    public string FailureReason => "无法读取账户信息";

    public Task<Fact<AccountFacts>> CollectAsync(CancellationToken cancellationToken)
    {
        var systems = WmiReader.Query(Scope, "SELECT UserName FROM Win32_ComputerSystem", cancellationToken);
        var consoleUser = systems.Count > 0 ? WmiValues.String(systems[0], "UserName") : null;

        var members = WmiReader.QueryRelated(
            Scope,
            $"SELECT * FROM Win32_Group WHERE LocalAccount = TRUE AND SID = '{AdministratorsSid}'",
            relationshipClass: "Win32_GroupUser",
            relatedRole: "PartComponent",
            thisRole: "GroupComponent",
            cancellationToken) ?? throw new InvalidDataException("The local Administrators group was not found.");
        var memberNames = members
            .Select(m => $@"{WmiValues.String(m, "Domain")}\{WmiValues.String(m, "Name")}")
            .ToList();

        var users = WmiReader.Query(Scope, "SELECT SID, Disabled FROM Win32_UserAccount WHERE LocalAccount = TRUE", cancellationToken);

        return Task.FromResult(Fact<AccountFacts>.Of(new AccountFacts
        {
            ConsoleUserName = consoleUser,
            ConsoleUserIsAdministrator = IsMember(consoleUser, memberNames),
            AdministratorMemberCount = memberNames.Count,
            BuiltinAdministratorEnabled = IsEnabled(users, "-500"),
            GuestEnabled = IsEnabled(users, "-501"),
        }));
    }

    /// <summary>只看直接成员，“域\名称”不区分大小写；无人登录时为 null。</summary>
    internal static bool? IsMember(string? consoleUser, IReadOnlyCollection<string> memberNames) =>
        consoleUser is null ? null : memberNames.Contains(consoleUser, StringComparer.OrdinalIgnoreCase);

    private static bool IsEnabled(IReadOnlyList<IReadOnlyDictionary<string, object?>> users, string ridSuffix)
    {
        var account = users.FirstOrDefault(u => WmiValues.String(u, "SID")?.EndsWith(ridSuffix, StringComparison.Ordinal) == true);
        return account is not null && WmiValues.Bool(account, "Disabled") == false;
    }
}
