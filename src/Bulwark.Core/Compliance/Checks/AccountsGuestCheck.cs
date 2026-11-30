using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class AccountsGuestCheck : IComplianceCheck
{
    public string Id => "accounts.guest";

    public string Title => "来宾账户已禁用";

    public ComplianceCategory Category => ComplianceCategory.Accounts;

    public ComplianceSeverity Severity => ComplianceSeverity.Medium;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Accounts.Value is not { } accounts)
        {
            return CheckResults.Unavailable(Id, facts.Accounts);
        }

        return accounts.GuestEnabled
            ? CheckResults.Fail(
                Id,
                "来宾账户已启用，任何人都可以不用密码登录这台电脑",
                "在开始菜单中搜索“计算机管理”，打开“本地用户和组 → 用户”，双击“Guest”，勾选“账户已禁用”。家庭版没有该界面，可以搜索“命令提示符”，右键“以管理员身份运行”，输入 net user Guest /active:no 后回车。")
            : CheckResults.Pass(Id, "来宾账户已禁用");
    }
}
