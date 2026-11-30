using Bulwark.Platform.Windows.Autostart;

namespace Bulwark.Platform.Windows.Tests.Autostart;

public sealed class UserEnvironmentExpanderTests
{
    private static readonly Dictionary<string, string> System = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemRoot"] = @"C:\Windows",
        ["ProgramFiles"] = @"C:\Program Files",
        ["USERPROFILE"] = @"C:\Windows\system32\config\systemprofile",
        ["APPDATA"] = @"C:\Windows\system32\config\systemprofile\AppData\Roaming",
        ["LOCALAPPDATA"] = @"C:\Windows\system32\config\systemprofile\AppData\Local",
    };

    [Theory]
    [InlineData(@"%USERPROFILE%\bin\a.exe", @"C:\Users\alice\bin\a.exe")]
    [InlineData(@"%APPDATA%\Contoso\a.exe", @"C:\Users\alice\AppData\Roaming\Contoso\a.exe")]
    [InlineData(@"%LocalAppData%\Contoso\a.exe -x %SystemRoot%", @"C:\Users\alice\AppData\Local\Contoso\a.exe -x C:\Windows")]
    public void Expand_UserScope_UsesProfilePath(string value, string expected)
    {
        var expander = new UserEnvironmentExpander(@"C:\Users\alice\", System);

        Assert.Equal(expected, expander.Expand(value));
    }

    [Fact]
    public void Expand_MachineScope_UsesSystemEnvironmentOnly()
    {
        var expander = new UserEnvironmentExpander(null, System);

        Assert.Equal(@"C:\Windows\system32\config\systemprofile\x.exe", expander.Expand(@"%USERPROFILE%\x.exe"));
        Assert.Equal(@"C:\Program Files\a.exe", expander.Expand(@"%programfiles%\a.exe"));
    }

    [Theory]
    [InlineData(@"%NOPE%\a.exe", @"%NOPE%\a.exe")]
    [InlineData(@"50% off %SystemRoot%", @"50% off C:\Windows")]
    [InlineData("%%SystemRoot%", @"%C:\Windows")]
    [InlineData("a%", "a%")]
    [InlineData("no variables", "no variables")]
    public void Expand_UnknownOrUnmatched_LeftAsIs(string value, string expected)
    {
        var expander = new UserEnvironmentExpander(@"C:\Users\alice", System);

        Assert.Equal(expected, expander.Expand(value));
    }
}
