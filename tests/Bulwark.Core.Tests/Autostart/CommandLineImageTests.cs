using Bulwark.Core.Autostart;

namespace Bulwark.Core.Tests.Autostart;

public sealed class CommandLineImageTests
{
    private const string SystemRoot = @"C:\Windows";

    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        @"C:\Program Files\Contoso App\app.exe",
        @"C:\Program Files\Contoso App\helper.exe",
        @"C:\Tools\tool.exe",
        @"C:\Windows\System32\notepad.exe",
        @"C:\Windows\explorer.exe",
        @"C:\Windows\System32\rundll32.exe",
        @"C:\Windows\System32\regsvr32.exe",
        @"C:\Windows\System32\mshta.exe",
        @"C:\Windows\System32\wscript.exe",
        @"C:\Windows\System32\cmd.exe",
        @"C:\Windows\System32\shell32.dll",
        @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe",
        @"C:\x\a.dll",
        @"C:\a b\c.dll",
        @"C:\x.dll",
        @"C:\scripts\run.vbs",
    };

    private static ResolvedImage Resolve(string commandLine) => CommandLineImage.Resolve(commandLine, Files.Contains, SystemRoot);

    [Theory]
    [InlineData(@"""C:\Program Files\Contoso App\app.exe"" --minimized", @"C:\Program Files\Contoso App\app.exe")]
    [InlineData(@"""C:\Missing Dir\gone.exe"" /x", @"C:\Missing Dir\gone.exe")]
    [InlineData(@"""C:\Program Files\Contoso App\app.exe", @"C:\Program Files\Contoso App\app.exe")]
    public void Resolve_QuotedPath_ReturnsQuotedPart(string commandLine, string expected) =>
        Assert.Equal(new ResolvedImage(expected, false), Resolve(commandLine));

    [Theory]
    [InlineData(@"C:\Program Files\Contoso App\app.exe --minimized", @"C:\Program Files\Contoso App\app.exe")]
    [InlineData(@"C:\Program Files\Contoso App\helper.exe", @"C:\Program Files\Contoso App\helper.exe")]
    public void Resolve_UnquotedPathWithSpaces_ReturnsFirstExistingCandidate(string commandLine, string expected) =>
        Assert.Equal(new ResolvedImage(expected, false), Resolve(commandLine));

    [Theory]
    [InlineData(@"C:\Tools\tool -x", @"C:\Tools\tool.exe")]
    [InlineData(@"C:\Program Files\Contoso App\app --minimized", @"C:\Program Files\Contoso App\app.exe")]
    [InlineData(@"""C:\Tools\tool""", @"C:\Tools\tool.exe")]
    public void Resolve_ExeOmitted_AppendsExe(string commandLine, string expected) =>
        Assert.Equal(new ResolvedImage(expected, false), Resolve(commandLine));

    [Fact]
    public void Resolve_FullPathThatDoesNotExist_ReturnsFirstToken() =>
        Assert.Equal(new ResolvedImage(@"C:\Missing\app.exe", false), Resolve(@"C:\Missing\app.exe -x"));

    [Theory]
    [InlineData("notepad.exe", @"C:\Windows\System32\notepad.exe")]
    [InlineData("notepad", @"C:\Windows\System32\notepad.exe")]
    [InlineData("explorer.exe /n", @"C:\Windows\explorer.exe")]
    public void Resolve_FileNameOnly_SearchesSystem32ThenSystemRoot(string commandLine, string expected) =>
        Assert.Equal(new ResolvedImage(expected, false), Resolve(commandLine));

    [Fact]
    public void Resolve_FileNameOnlyNotFound_ReturnsNull() =>
        Assert.Equal(new ResolvedImage(null, false), Resolve("nothere.exe /x"));

    [Theory]
    [InlineData(@"rundll32 C:\x\a.dll,Entry", @"C:\x\a.dll")]
    [InlineData(@"rundll32.exe ""C:\a b\c.dll"",#1", @"C:\a b\c.dll")]
    [InlineData(@"C:\Windows\System32\rundll32.exe shell32.dll,Control_RunDLL", @"C:\Windows\System32\shell32.dll")]
    [InlineData(@"regsvr32 /s /i:x C:\x.dll", @"C:\x.dll")]
    [InlineData(@"wscript.exe //B ""C:\scripts\run.vbs""", @"C:\scripts\run.vbs")]
    public void Resolve_HostWithTarget_ReturnsTarget(string commandLine, string expected) =>
        Assert.Equal(new ResolvedImage(expected, false), Resolve(commandLine));

    [Theory]
    [InlineData("mshta http://example.invalid/a.hta", @"C:\Windows\System32\mshta.exe")]
    [InlineData(@"mshta vbscript:Execute(""x"")", @"C:\Windows\System32\mshta.exe")]
    [InlineData("mshta.exe", @"C:\Windows\System32\mshta.exe")]
    [InlineData("rundll32.exe", @"C:\Windows\System32\rundll32.exe")]
    [InlineData("rundll32 nothere.dll,Entry", @"C:\Windows\System32\rundll32.exe")]
    [InlineData("cmd /c start x.exe", @"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe -enc AAAA", @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe")]
    public void Resolve_HostWithoutReliableTarget_KeepsHostAndMarksScriptHost(string commandLine, string expected) =>
        Assert.Equal(new ResolvedImage(expected, true), Resolve(commandLine));

    [Theory]
    [InlineData("powershell -enc AAAA")]
    [InlineData("pwsh -File x.ps1")]
    public void Resolve_ScriptHostNotInSearchPath_StillMarksScriptHost(string commandLine) =>
        Assert.True(Resolve(commandLine).IsScriptHost);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"""""")]
    public void Resolve_Empty_ReturnsNull(string commandLine) =>
        Assert.Equal(new ResolvedImage(null, false), Resolve(commandLine));

    [Theory]
    [InlineData(@"RUNDLL32.EXE C:\X\A.DLL,Entry", @"C:\X\A.DLL", false)]
    [InlineData(@"""C:\WINDOWS\SYSTEM32\CMD.EXE"" /c x", @"C:\WINDOWS\SYSTEM32\CMD.EXE", true)]
    [InlineData(@"c:\program files\contoso app\APP.EXE -x", @"c:\program files\contoso app\APP.EXE", false)]
    public void Resolve_MixedCase_IsCaseInsensitive(string commandLine, string expected, bool isScriptHost) =>
        Assert.Equal(new ResolvedImage(expected, isScriptHost), Resolve(commandLine));
}
