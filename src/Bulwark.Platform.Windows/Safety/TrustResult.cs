namespace Bulwark.Platform.Windows.Safety;

/// <param name="Reason">中文说明，显示在安全状态中。</param>
public sealed record TrustResult(bool IsTrusted, string Reason)
{
    public static TrustResult Trusted { get; } = new(true, "受信任");

    public static TrustResult Untrusted(string reason) => new(false, reason);
}
