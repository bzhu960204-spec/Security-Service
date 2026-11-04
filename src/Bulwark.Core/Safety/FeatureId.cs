using System.Text.RegularExpressions;

namespace Bulwark.Core.Safety;

/// <summary>功能标识，例如 "autostart.guard"、"system.panic"（ADR-0004 §3）。</summary>
public readonly partial record struct FeatureId
{
    public FeatureId(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        if (!ValuePattern().IsMatch(value))
        {
            throw new ArgumentException(
                $"Feature id '{value}' must match ^[a-z0-9]+(\\.[a-z0-9_-]+)*$.",
                nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;

    // 用 \z 而不是 $，避免结尾换行符被放过
    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9_-]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ValuePattern();
}
