using System.Diagnostics.CodeAnalysis;

using Bulwark.Core.Compliance.Facts;

namespace Bulwark.Core.Compliance.Checks;

/// <summary>依赖 Defender 处于活动状态的规则的公共前置判断（T1.4 §4）。</summary>
internal static class DefenderPrecondition
{
    public const string NormalMode = "Normal";

    public const string NotPrimaryDetail = "Defender 不是当前的主防护";

    /// <summary>
    /// Defender 事实可用且 <c>AmRunningMode == Normal</c> 时返回 true；
    /// 否则返回 false，并给出 Unknown（事实不可用）或 NotApplicable（不是主防护）的结果。
    /// </summary>
    public static bool TryGetActive(
        ComplianceFacts facts,
        string checkId,
        [NotNullWhen(true)] out DefenderFacts? defender,
        [NotNullWhen(false)] out ComplianceCheckResult? result)
    {
        if (!facts.Defender.IsAvailable)
        {
            defender = null;
            result = CheckResults.Unavailable(checkId, facts.Defender);
            return false;
        }

        if (!string.Equals(facts.Defender.Value.AmRunningMode, NormalMode, StringComparison.Ordinal))
        {
            defender = null;
            result = CheckResults.NotApplicable(checkId, NotPrimaryDetail);
            return false;
        }

        defender = facts.Defender.Value;
        result = null;
        return true;
    }
}
