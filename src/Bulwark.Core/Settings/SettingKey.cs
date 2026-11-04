using System.Text.RegularExpressions;

namespace Bulwark.Core.Settings;

public static partial class SettingKey
{
    /// <summary>键必须是小写点分格式，例如 feature.autostart.guard.mode；否则抛出 <see cref="ArgumentException"/>。</summary>
    public static void Validate(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (!KeyPattern().IsMatch(key))
        {
            throw new ArgumentException(
                $"Setting key '{key}' must match ^[a-z0-9]+(\\.[a-z0-9_-]+)*$.",
                nameof(key));
        }
    }

    // 用 \z 而不是 $，避免结尾换行符被放过
    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9_-]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
