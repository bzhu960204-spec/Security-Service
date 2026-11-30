namespace Bulwark.Core.Compliance.Facts;

public sealed record EncryptionFacts
{
    public required EncryptionProtection SystemDriveProtection { get; init; }
}
