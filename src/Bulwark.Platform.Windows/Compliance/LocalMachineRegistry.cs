using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>只读访问 HKLM 的 64 位视图（ADR-0010 §2）。从不以可写方式打开键。</summary>
internal static class LocalMachineRegistry
{
    public static RegistryKey? OpenKey(string path)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        return root.OpenSubKey(path, writable: false);
    }

    public static bool KeyExists(string path)
    {
        using var key = OpenKey(path);
        return key is not null;
    }

    /// <summary>键或值不存在时返回 null。</summary>
    public static object? GetValue(string path, string name)
    {
        using var key = OpenKey(path);
        return key?.GetValue(name);
    }

    /// <summary>DWORD 值；不存在或不是 DWORD 时返回 null。</summary>
    public static int? GetDword(string path, string name) => GetValue(path, name) is int value ? value : null;
}
