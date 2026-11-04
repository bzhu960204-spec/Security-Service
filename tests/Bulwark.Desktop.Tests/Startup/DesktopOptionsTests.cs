using Bulwark.Desktop.Startup;

namespace Bulwark.Desktop.Tests.Startup;

public sealed class DesktopOptionsTests
{
    [Fact]
    public void Parse_NoArguments_IsProductionAndVisible()
    {
        var options = DesktopOptions.Parse([]);

        Assert.False(options.Development);
        Assert.False(options.StartMinimized);
        Assert.Equal("https://bulwark-ui.example", options.AllowedOrigin);
        Assert.Equal("Production", options.EnvironmentName);
        Assert.Equal(@"Local\Bulwark.Desktop", options.SingleInstanceMutexName);
        Assert.Equal(@"Local\Bulwark.Desktop.Activate", options.ActivateEventName);
        Assert.Equal("WebView2", options.WebViewDataFolderName);
    }

    [Fact]
    public void Parse_DevAndMinimized_SetsBothFlags()
    {
        var options = DesktopOptions.Parse(["--dev", "--minimized"]);

        Assert.True(options.Development);
        Assert.True(options.StartMinimized);
        Assert.Equal("http://localhost:5173", options.AllowedOrigin);
        Assert.Equal("Development", options.EnvironmentName);
        Assert.Equal(@"Local\Bulwark.Desktop.Dev", options.SingleInstanceMutexName);
        Assert.Equal("WebView2Dev", options.WebViewDataFolderName);
    }

    [Fact]
    public void Parse_UnknownArgumentsAndMixedCase_AreIgnoredOrCaseInsensitive()
    {
        var options = DesktopOptions.Parse(["--unknown", "--DEV"]);

        Assert.True(options.Development);
        Assert.False(options.StartMinimized);
    }

    [Theory]
    [InlineData("0.1.0+abcdef", "0.1.0")]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("1.2.3-beta.1+sha", "1.2.3-beta.1")]
    [InlineData("", "0.0.0")]
    [InlineData(null, "0.0.0")]
    public void Normalize_InformationalVersion_StripsCommitSuffix(string? input, string expected)
    {
        Assert.Equal(expected, DesktopVersion.Normalize(input));
    }

    [Fact]
    public void Current_Always_HasNoCommitSuffix()
    {
        Assert.DoesNotContain('+', DesktopVersion.Current);
        Assert.NotEmpty(DesktopVersion.Current);
    }
}
