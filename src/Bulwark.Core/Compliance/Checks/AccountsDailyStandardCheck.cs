using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

public sealed class AccountsDailyStandardCheck : IComplianceCheck
{
    public string Id => "accounts.daily-standard";

    public string Title => "日常账号不是管理员";

    public ComplianceCategory Category => ComplianceCategory.Accounts;

    public ComplianceSeverity Severity => ComplianceSeverity.High;

    public ComplianceCheckResult Evaluate(ComplianceFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Accounts.Value is not { } accounts)
        {
            return CheckResults.Unavailable(Id, facts.Accounts);
        }

        return accounts.ConsoleUserIsAdministrator switch
        {
            false => CheckResults.Pass(Id, "当前登录的账号是标准用户"),
            true => CheckResults.Fail(
                Id,
                "当前登录的账号是管理员，恶意程序更容易获得最高权限",
                "建议新建一个专门用于安装软件、修改设置的管理员账号，日常使用的账号改为标准用户：" +
                "1. 打开“设置 → 账户 → 其他用户”，点击“添加账户”，创建新账号后点击“更改账户类型”，选择“管理员”；" +
                "2. 注销并用新的管理员账号登录，确认可以正常使用；" +
                "3. 回到“设置 → 账户 → 其他用户”，把原来的日常账号改为“标准用户”。" +
                "以后需要管理员权限时，系统会弹窗要求输入管理员密码。请务必先确认新的管理员账号能正常登录，再修改原账号，否则可能无法再更改系统设置。"),
            null => CheckResults.NotApplicable(Id, "当前没有用户登录"),
        };
    }
}
