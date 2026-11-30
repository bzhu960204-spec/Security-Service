using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.Autostart;

namespace Bulwark.Platform.Windows.Tests.Autostart;

public sealed class ServiceImageTests
{
    private const string SystemRoot = @"C:\Windows";

    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        @"C:\Windows\System32\svchost.exe",
        @"C:\Windows\System32\wuaueng.dll",
        @"C:\Windows\System32\drivers\contoso.sys",
        @"C:\Program Files\Contoso\agent.exe",
    };

    private static readonly UserEnvironmentExpander Expander = new(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["SystemRoot"] = SystemRoot,
        ["windir"] = SystemRoot,
    });

    private static ServiceImage Resolve(string? imagePath, string? serviceDll = null, bool isDriver = false, string name = "svc") =>
        ServiceImage.Resolve(imagePath, serviceDll, isDriver, name, Expander, Files.Contains, SystemRoot);

    [Fact]
    public void Resolve_SvchostWithServiceDll_UsesExpandedServiceDll()
    {
        var image = Resolve(@"%SystemRoot%\system32\svchost.exe -k netsvcs -p", @"%windir%\system32\wuaueng.dll");

        Assert.True(image.HostedBySvchost);
        Assert.Equal(new ResolvedImage(@"C:\Windows\system32\wuaueng.dll", false), image.Image);
    }

    [Fact]
    public void Resolve_SvchostWithQuotedServiceDll_StripsQuotes()
    {
        var image = Resolve(@"C:\Windows\System32\svchost.exe -k LocalService", @"""C:\Windows\System32\wuaueng.dll""");

        Assert.Equal(@"C:\Windows\System32\wuaueng.dll", image.Image?.Path);
    }

    [Fact]
    public void Resolve_SvchostWithoutServiceDll_Unresolved()
    {
        var image = Resolve(@"%SystemRoot%\System32\svchost.exe -k LocalService", null);

        Assert.True(image.HostedBySvchost);
        Assert.Null(image.Image);
    }

    [Fact]
    public void Resolve_OwnProcessService_UsesImagePath()
    {
        var image = Resolve(@"""C:\Program Files\Contoso\agent.exe"" /service", @"C:\ignored.dll");

        Assert.False(image.HostedBySvchost);
        Assert.Equal(new ResolvedImage(@"C:\Program Files\Contoso\agent.exe", false), image.Image);
    }

    [Theory]
    [InlineData(@"\SystemRoot\System32\drivers\contoso.sys")]
    [InlineData(@"System32\drivers\contoso.sys")]
    [InlineData(@"\??\C:\Windows\System32\drivers\contoso.sys")]
    public void Resolve_DriverKernelPathForms_Normalized(string imagePath)
    {
        var image = Resolve(imagePath, isDriver: true, name: "contoso");

        Assert.Equal(@"C:\Windows\System32\drivers\contoso.sys", image.Image?.Path, ignoreCase: true);
    }

    [Fact]
    public void Resolve_DriverWithoutImagePath_UsesDefaultDriverLocation() =>
        Assert.Equal(@"C:\Windows\System32\drivers\contoso.sys", Resolve(null, isDriver: true, name: "contoso").Image?.Path);

    [Fact]
    public void Resolve_ServiceWithoutImagePath_Unresolved() => Assert.Null(Resolve(null).Image);

    [Theory]
    [InlineData(0x10, 2, AutostartKind.Service)]
    [InlineData(0x20, 2, AutostartKind.Service)]
    [InlineData(0x110, 2, AutostartKind.Service)]
    [InlineData(0x1, 0, AutostartKind.Driver)]
    [InlineData(0x2, 1, AutostartKind.Driver)]
    public void Classify_TypeAndStart_ReturnsKind(int type, int start, AutostartKind expected) =>
        Assert.Equal(expected, ServiceCollector.Classify(type, start));

    [Theory]
    [InlineData(0x10, 3)]
    [InlineData(0x10, 4)]
    [InlineData(0x1, 3)]
    [InlineData(0x4, 2)]
    [InlineData(null, 2)]
    [InlineData(0x10, null)]
    public void Classify_ManualDisabledOrOtherType_Null(int? type, int? start) =>
        Assert.Null(ServiceCollector.Classify(type, start));
}
