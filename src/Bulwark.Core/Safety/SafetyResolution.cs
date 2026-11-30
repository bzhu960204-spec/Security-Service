namespace Bulwark.Core.Safety;

/// <summary>最终上限以及每个来源的情况（7 个来源总是全部列出）。</summary>
public sealed record SafetyResolution(SafetyCeiling Ceiling, IReadOnlyList<CeilingSourceResult> Sources);
