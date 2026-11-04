namespace Bulwark.Cli;

/// <summary>Cli 退出码（ADR-0006 §7）。</summary>
internal static class ExitCodes
{
    public const int Success = 0;
    public const int GeneralError = 1;
    public const int UsageError = 2;
    public const int AccessDenied = 3;
    public const int ServiceUnavailable = 4;
    public const int PartialSuccess = 5;
}
