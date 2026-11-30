namespace Bulwark.Core.Compliance.Facts;

public sealed record OsFacts
{
    /// <summary>例如 <c>Core</c>、<c>CoreSingleLanguage</c>、<c>Professional</c>、<c>Enterprise</c>。</summary>
    public required string EditionId { get; init; }

    public bool IsHomeEdition => EditionId.StartsWith("Core", StringComparison.Ordinal);

    public required int BuildNumber { get; init; }

    /// <summary>例如 <c>24H2</c>；旧系统为 null。</summary>
    public string? DisplayVersion { get; init; }

    public bool IsWindows11 => BuildNumber >= 22000;
}
