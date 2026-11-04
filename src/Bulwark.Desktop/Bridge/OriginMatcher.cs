namespace Bulwark.Desktop.Bridge;

/// <summary>应用源比较：只比较 scheme + host + port，不比较路径，不区分大小写（ADR-0008 §4）。</summary>
internal static class OriginMatcher
{
    public static bool Matches(Uri allowedOrigin, string? candidate) =>
        Uri.TryCreate(candidate, UriKind.Absolute, out var uri)
        && string.Equals(uri.Scheme, allowedOrigin.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(uri.Host, allowedOrigin.Host, StringComparison.OrdinalIgnoreCase)
        && uri.Port == allowedOrigin.Port;
}
