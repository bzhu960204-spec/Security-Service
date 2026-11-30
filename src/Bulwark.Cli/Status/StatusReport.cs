namespace Bulwark.Cli.Status;

/// <summary>bulwark-cli status --json 的输出。</summary>
internal sealed record StatusReport
{
    public required bool Installed { get; init; }

    public required string? State { get; init; }

    public required string? StartType { get; init; }

    public required string? BinaryPath { get; init; }

    public required IpcStatus Ipc { get; init; }
}
