using Bulwark.Core.Autostart;

namespace Bulwark.Core.Tests.Autostart;

public sealed class AutostartKeyTests
{
    private const string RunKey = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    [Fact]
    public void Create_Machine_FormatsAllPartsInLowerCase() =>
        Assert.Equal(
            @"registryrun|machine|machine|hklm\software\microsoft\windows\currentversion\run|onedrive",
            AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.Machine, null, RunKey, "OneDrive"));

    [Fact]
    public void Create_DifferentCase_SameKey() =>
        Assert.Equal(
            AutostartKey.Create(AutostartKind.Service, AutostartScope.Machine, null, @"HKLM\SYSTEM\CurrentControlSet\Services\Foo", "Foo"),
            AutostartKey.Create(AutostartKind.Service, AutostartScope.Machine, null, @"hklm\system\currentcontrolset\services\FOO", "FOO"));

    [Fact]
    public void Create_LongRegistryRoot_NormalizedToShortRoot()
    {
        Assert.Equal(
            AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.Machine, null, RunKey, "x"),
            AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.Machine, null, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "x"));
        Assert.Equal(
            AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.User, "S-1-5-21-1-2-3-1001", @"HKU\S-1-5-21-1-2-3-1001\Software\Run", "x"),
            AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.User, "S-1-5-21-1-2-3-1001", @"HKEY_USERS\S-1-5-21-1-2-3-1001\Software\Run", "x"));
    }

    [Fact]
    public void Create_SameLocationDifferentUsers_DifferentKeys()
    {
        const string location = @"C:\Users\Public\Startup";
        var first = AutostartKey.Create(AutostartKind.StartupFolder, AutostartScope.User, "S-1-5-21-1-2-3-1001", location, "a.lnk");
        var second = AutostartKey.Create(AutostartKind.StartupFolder, AutostartScope.User, "S-1-5-21-1-2-3-1002", location, "a.lnk");

        Assert.NotEqual(first, second);
        Assert.StartsWith("startupfolder|user|s-1-5-21-1-2-3-1001|", first, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_DifferentKindSameLocationAndName_DifferentKeys() =>
        Assert.NotEqual(
            AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.Machine, null, RunKey, "x"),
            AutostartKey.Create(AutostartKind.RegistryRunOnce, AutostartScope.Machine, null, RunKey, "x"));

    [Fact]
    public void Create_UserScopeWithoutSid_Throws() =>
        Assert.Throws<ArgumentException>(() => AutostartKey.Create(AutostartKind.RegistryRun, AutostartScope.User, null, RunKey, "x"));
}
