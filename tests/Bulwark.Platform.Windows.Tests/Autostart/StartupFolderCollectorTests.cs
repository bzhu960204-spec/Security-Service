using Bulwark.Platform.Windows.Autostart;

namespace Bulwark.Platform.Windows.Tests.Autostart;

public sealed class StartupFolderCollectorTests
{
    private static readonly UserEnvironmentExpander Expander = new(@"C:\Users\alice", new Dictionary<string, string>());

    [Fact]
    public void UserFolder_ConfiguredValue_ExpandedWithUserProfile() =>
        Assert.Equal(
            @"C:\Users\alice\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup",
            StartupFolderCollector.UserFolder(@"%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup", @"C:\Users\alice", Expander));

    [Fact]
    public void UserFolder_NotConfigured_DefaultUnderProfile() =>
        Assert.Equal(
            @"C:\Users\alice\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup",
            StartupFolderCollector.UserFolder(null, @"C:\Users\alice\", Expander));

    [Fact]
    public void UserFolder_NoValueAndNoProfile_Null() => Assert.Null(StartupFolderCollector.UserFolder(" ", null, Expander));

    [Theory]
    [InlineData(@"C:\Windows\system32\userinit.exe,", @"C:\Windows\system32\userinit.exe")]
    [InlineData(@" , explorer.exe", "explorer.exe")]
    [InlineData(",", "")]
    public void WinlogonFirstListItem_CommaSeparated_FirstNonEmpty(string value, string expected) =>
        Assert.Equal(expected, WinlogonCollector.FirstListItem(value));

    [Theory]
    [InlineData(@"C:\a\one.dll C:\b\two.dll", @"C:\a\one.dll")]
    [InlineData(@"C:\a\one.dll,C:\b\two.dll", @"C:\a\one.dll")]
    [InlineData(@"""C:\a b\one.dll"" two.dll", @"C:\a b\one.dll")]
    public void AppInitFirstDll_List_FirstDll(string value, string expected) =>
        Assert.Equal(expected, AppInitCollector.FirstDll(value));
}
