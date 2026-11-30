using System.IO;

using Bulwark.Desktop.Notifications;
using Bulwark.Testing;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.Tests.Notifications;

public sealed class DesktopPreferencesStoreTests : IDisposable
{
    private readonly TempDirectory _temp = TempDirectory.Create();
    private readonly ListLogger<DesktopPreferencesStore> _logger = new();
    private readonly string _directory;
    private readonly string _filePath;

    public DesktopPreferencesStoreTests()
    {
        _directory = Path.Combine(_temp.Path, "Bulwark");
        _filePath = Path.Combine(_directory, "desktop.json");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    private DesktopPreferencesStore CreateStore() => new(_filePath, _logger);

    [Fact]
    public async Task GetAsync_FileMissing_ReturnsNotificationsEnabled()
    {
        using var store = CreateStore();

        var preferences = await store.GetAsync(Ct);

        Assert.True(preferences.NotificationsEnabled);
    }

    [Fact]
    public async Task SetAsync_ThenNewStore_ReadsBackWrittenValue()
    {
        using (var store = CreateStore())
        {
            await store.SetAsync(new DesktopPreferences { NotificationsEnabled = false }, Ct);
            Assert.False((await store.GetAsync(Ct)).NotificationsEnabled);
        }

        using var reopened = CreateStore();
        Assert.False((await reopened.GetAsync(Ct)).NotificationsEnabled);
        Assert.Contains("\"enabled\": false", await File.ReadAllTextAsync(_filePath, Ct), StringComparison.Ordinal);
        Assert.False(File.Exists(_filePath + ".tmp"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"notifications\":{\"enabled\":\"no\"}}")]
    [InlineData("{\"notifications\":false}")]
    public async Task GetAsync_CorruptFile_ReturnsDefaultsAndLogsWarning(string content)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(_filePath, content, Ct);
        using var store = CreateStore();

        var preferences = await store.GetAsync(Ct);

        Assert.True(preferences.NotificationsEnabled);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task SetAsync_CorruptFile_IsReplaced()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(_filePath, "{ not json", Ct);
        using var store = CreateStore();

        await store.SetAsync(new DesktopPreferences { NotificationsEnabled = false }, Ct);

        using var reopened = CreateStore();
        Assert.False((await reopened.GetAsync(Ct)).NotificationsEnabled);
    }
}
