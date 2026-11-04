namespace Bulwark.Contracts;

public sealed record ServerInfo
{
    public required string ProductVersion { get; init; }

    public required int ApiVersion { get; init; }

    /// <summary>"Production" / "Development"。</summary>
    public required string Environment { get; init; }

    public required DateTimeOffset StartedAtUtc { get; init; }

    public required long UptimeSeconds { get; init; }
}
