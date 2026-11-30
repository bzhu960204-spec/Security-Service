using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class AccountsBuiltinAdminCheck : IComplianceCheck
{
    public string Id => "accounts.builtin-admin";

    public string Title => "内置 Administrator 已禁用";

    public ComplianceCategory Category => ComplianceCategory.Accounts;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Accounts.Value is not { } accounts)
        {
            return CheckResults.Unavailable(Id, facts.Accounts);
        }

        return accounts.BuiltinAdministratorEnabled
            ? CheckResults.Warning(
                Id,
                "系统内置的 Administrator 账户已启用，它是常见的密码猜测目标",
                "先确认你有另一个可以正常登录的管理员账号，然后在开始菜单中搜索“计算机管理”，打开“本地用户和组 → 用户”，双击“Administrator”，勾选“账户已禁用”。家庭版没有该界面，可以搜索“命令提示符”，右键“以管理员身份运行”，输入 net user Administrator /active:no 后回车。")
            : CheckResults.Pass(Id, "内置 Administrator 账户已禁用");
    }
}
