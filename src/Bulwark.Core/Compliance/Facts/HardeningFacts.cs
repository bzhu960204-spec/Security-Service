namespace Bulwark.Core.Compliance.Facts;

public sealed record HardeningFacts
{
    public required bool UacEnabled { get; init; }

    public required int ConsentPromptBehaviorAdmin { get; init; }

    public required bool PromptOnSecureDesktop { get; init; }

    /// <summary>null 表示没有任何配置（Windows 默认开启）。</summary>
    public bool? SmartScreenEnabled { get; init; }

    public required bool AutoRunDisabledForAllDrives { get; init; }

    public bool? Smb1ServerEnabled { get; init; }

    public required bool RemoteDesktopEnabled { get; init; }
}
