using System.Text.RegularExpressions;

using Microsoft.Win32;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>枚举已加载配置单元的用户（ADR-0011 §2.1）。未登录用户的配置单元未加载，不采集。</summary>
internal static partial class AutostartUsers
{
    private const string ProfileListPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList";

    /// <summary>本地 / 微软账户（S-1-5-21-…）与 Azure AD 账户（S-1-12-1-…）；排除 _Classes 子键。</summary>
    public static bool IsUserHive(string name) => UserSidPattern().IsMatch(name);

    public static List<AutostartUser> Enumerate()
    {
        var users = new List<AutostartUser>();
        using var localMachine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        foreach (var name in Registry.Users.GetSubKeyNames())
        {
            if (!IsUserHive(name))
            {
                continue;
            }

            using var profile = localMachine.OpenSubKey($@"{ProfileListPath}\{name}", writable: false);
            var profilePath = profile?.GetValue("ProfileImagePath") as string;
            users.Add(new AutostartUser(name, string.IsNullOrWhiteSpace(profilePath) ? null : profilePath));
        }

        return users;
    }

    // \z 而不是 $：不放过结尾换行符；_Classes 含下划线，不会匹配
    [GeneratedRegex(@"^S-1-(5-21|12-1)-[0-9-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex UserSidPattern();
}
