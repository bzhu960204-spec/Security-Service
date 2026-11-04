namespace Bulwark.Storage;

/// <summary>时间与 UTC Unix 毫秒之间的转换（ADR-0005 §4）。</summary>
internal static class UnixMillis
{
    public static long ToUnixMs(DateTimeOffset value) => value.ToUnixTimeMilliseconds();

    public static DateTimeOffset FromUnixMs(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value);
}
