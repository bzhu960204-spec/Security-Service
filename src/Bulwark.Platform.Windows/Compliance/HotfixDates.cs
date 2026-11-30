using System.Globalization;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>解析 Win32_QuickFixEngineering.InstalledOn（ADR-0010 §2、T1.20）。</summary>
internal static class HotfixDates
{
    private static readonly string[] DateFormats = ["M/d/yyyy", "yyyyMMdd"];

    /// <summary>
    /// 支持 <c>M/d/yyyy</c>、<c>yyyyMMdd</c>（按 UTC 当天零点）以及部分系统上出现的 16 位十六进制 FILETIME（例如 <c>01d5f2…</c>）。
    /// 都无法解析时返回 false，调用方忽略该条记录。
    /// </summary>
    public static bool TryParse(string? value, out DateTimeOffset installedOn)
    {
        installedOn = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (DateTimeOffset.TryParseExact(
            text,
            DateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out installedOn))
        {
            return true;
        }

        // 8 位纯数字已按 yyyyMMdd 处理；FILETIME 固定为 16 位十六进制
        if (text.Length == 16
            && long.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var fileTime)
            && fileTime > 0)
        {
            try
            {
                installedOn = DateTimeOffset.FromFileTime(fileTime).ToUniversalTime();
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                installedOn = default;
                return false;
            }
        }

        installedOn = default;
        return false;
    }
}
