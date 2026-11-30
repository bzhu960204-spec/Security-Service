namespace Bulwark.Core.Compliance.Facts;

public sealed record SecureBootFacts
{
    /// <summary>null 表示传统 BIOS 启动。</summary>
    public bool? UefiSecureBootEnabled { get; init; }
}
