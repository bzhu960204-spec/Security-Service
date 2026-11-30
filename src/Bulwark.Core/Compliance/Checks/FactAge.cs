using System.Globalization;

namespace Bulwark.Core.Compliance.Checks;

/// <summary>以快照的 CollectedAt 为“现在”计算时间间隔；不读取系统时间。</summary>
internal static class FactAge
{
    /// <summary>时间在 <paramref name="collectedAt"/> 之后（时钟偏差）视为 0。</summary>
    public static TimeSpan Since(DateTimeOffset collectedAt, DateTimeOffset time)
    {
        var age = collectedAt - time;
        return age < TimeSpan.Zero ? TimeSpan.Zero : age;
    }

    public static string Describe(TimeSpan age) =>
        age < TimeSpan.FromDays(1)
            ? "不到 1 天前"
            : string.Create(CultureInfo.InvariantCulture, $"{(int)age.TotalDays} 天前");
}
