using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>只读注册表访问（从不以可写方式打开键）与位置字符串。</summary>
internal static class RegistryLocations
{
    public const string UserHiveFailure = "无法读取该用户的注册表";

    public static RegistryKey LocalMachine(RegistryView view) => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);

    /// <summary>32 位视图的位置写成 WOW6432Node 路径，与 64 位视图的条目区分开。</summary>
    public static string MachineLocation(string subPath, RegistryView view) =>
        view == RegistryView.Registry32 && subPath.StartsWith(@"SOFTWARE\", StringComparison.OrdinalIgnoreCase)
            ? $@"HKLM\SOFTWARE\WOW6432Node\{subPath[@"SOFTWARE\".Length..]}"
            : $@"HKLM\{subPath}";

    public static string UserLocation(string sid, string subPath) => $@"HKU\{sid}\{subPath}";

    /// <summary>用户配置单元的根；配置单元已卸载时抛出（由调用方记为该位置的错误）。</summary>
    public static RegistryKey OpenUserRoot(string sid) =>
        Registry.Users.OpenSubKey(sid, writable: false)
        ?? throw new InvalidOperationException("The user hive is no longer loaded.");

    /// <summary>字符串值的原始数据（不展开环境变量）；不存在或不是字符串时为 null。</summary>
    public static string? GetRawString(RegistryKey key, string name) =>
        key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

    /// <summary>键中所有值（名称不区分大小写）；键不存在时为空。</summary>
    public static Dictionary<string, object?> ReadValues(RegistryKey root, string subPath)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        using var key = root.OpenSubKey(subPath, writable: false);
        if (key is not null)
        {
            foreach (var name in key.GetValueNames())
            {
                values[name] = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            }
        }

        return values;
    }
}
