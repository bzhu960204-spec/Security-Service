namespace Bulwark.Core.Autostart;

/// <summary>自启动项的稳定标识（ADR-0011 §1.1）。</summary>
public static class AutostartKey
{
    private const string LongMachineRoot = @"HKEY_LOCAL_MACHINE\";
    private const string LongUsersRoot = @"HKEY_USERS\";

    /// <summary>
    /// <c>&lt;kind&gt;|&lt;scope&gt;|&lt;sid 或 machine&gt;|&lt;location&gt;|&lt;name&gt;</c>，全部小写；
    /// location 中的注册表根统一为 HKLM / HKU\&lt;SID&gt;。
    /// </summary>
    public static string Create(AutostartKind kind, AutostartScope scope, string? userSid, string location, string name)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(name);
        var owner = scope == AutostartScope.User
            ? (string.IsNullOrEmpty(userSid) ? throw new ArgumentException("User scope requires a SID.", nameof(userSid)) : userSid)
            : "machine";
        return string.Join('|', kind.ToString(), scope.ToString(), owner, NormalizeRoot(location), name)
            .ToLowerInvariant();
    }

    private static string NormalizeRoot(string location)
    {
        if (location.StartsWith(LongMachineRoot, StringComparison.OrdinalIgnoreCase))
        {
            return string.Concat(@"HKLM\", location.AsSpan(LongMachineRoot.Length));
        }

        if (location.StartsWith(LongUsersRoot, StringComparison.OrdinalIgnoreCase))
        {
            return string.Concat(@"HKU\", location.AsSpan(LongUsersRoot.Length));
        }

        return location;
    }
}
