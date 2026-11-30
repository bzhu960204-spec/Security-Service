using Bulwark.Contracts;

namespace Bulwark.Cli.Panic;

/// <summary>bulwark-cli panic --json 的输出。</summary>
internal sealed record PanicReport
{
    public required bool FlagWritten { get; init; }

    public bool ServiceReachable { get; init; }

    public PanicResult? Result { get; init; }

    public string? Message { get; init; }
}
