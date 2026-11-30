namespace Bulwark.Contracts;

public sealed record SafetySource
{
    /// <summary>Baseline / TrustedFile / EnvironmentVariable / HostProfile / PanicFlag / RuntimePanic / UntrustedDataRoot。</summary>
    public required string Name { get; init; }

    /// <summary>null 表示该来源不存在或未生效。</summary>
    public SafetyCeiling? Ceiling { get; init; }

    public required string Detail { get; init; }
}
