using Bulwark.Platform.Windows.Services;
using Bulwark.Testing;

namespace Bulwark.Platform.Windows.Tests.Services;

public sealed class ServiceManagerTests
{
    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task QueryAsync_KnownSystemService_ReturnsDetails()
    {
        var manager = new ServiceManager(TimeProvider.System);

        var details = await manager.QueryAsync("EventLog", TestContext.Current.CancellationToken);

        Assert.NotNull(details);
        Assert.Equal("Running", details.State);
        Assert.Equal("Automatic", details.StartType);
        Assert.Contains("svchost.exe", details.BinaryPath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task QueryAsync_MissingService_ReturnsNull()
    {
        var manager = new ServiceManager(TimeProvider.System);

        var details = await manager.QueryAsync("BulwarkNoSuchService" + Guid.NewGuid().ToString("N"), TestContext.Current.CancellationToken);

        Assert.Null(details);
    }

    [Fact]
    public void QuoteExecutablePath_PathWithSpaces_WrapsInQuotes() =>
        Assert.Equal(
            "\"C:\\Program Files\\Bulwark\\Bulwark.Service.exe\"",
            ServiceManager.QuoteExecutablePath(@"C:\Program Files\Bulwark\Bulwark.Service.exe"));

    [Theory]
    [InlineData(@"Bulwark.Service.exe")]
    [InlineData(@"Program Files\Bulwark\Bulwark.Service.exe")]
    [InlineData("\"C:\\Program Files\\Bulwark\\Bulwark.Service.exe\"")]
    [InlineData("")]
    public void QuoteExecutablePath_RelativeOrQuotedPath_Throws(string path) =>
        Assert.ThrowsAny<ArgumentException>(() => ServiceManager.QuoteExecutablePath(path));

    [Fact]
    public void ForBulwark_Always_UsesRequiredRecoveryPolicy()
    {
        var spec = ServiceCreationSpec.ForBulwark(@"C:\Program Files\Bulwark");

        Assert.Equal(BulwarkServiceInfo.ServiceName, spec.ServiceName);
        Assert.Equal(@"C:\Program Files\Bulwark\Bulwark.Service.exe", spec.ExecutablePath);
        Assert.Equal([TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)], spec.RestartDelays);
        Assert.Equal(TimeSpan.FromSeconds(86400), spec.FailureResetPeriod);
    }
}
