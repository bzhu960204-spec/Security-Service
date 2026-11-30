using System.IO;
using System.Text.Json;

using Microsoft.Extensions.Logging;

namespace Bulwark.Desktop.Notifications;

/// <summary>
/// desktop.json 的读写。格式：<c>{ "notifications": { "enabled": true } }</c>。
/// 文件不存在 → 默认值；无法解析 → 默认值并记录 Warning（不覆盖原文件，直到用户修改设置）。
/// </summary>
public sealed partial class DesktopPreferencesStore : IDesktopPreferencesStore, IDisposable
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _filePath;
    private readonly ILogger<DesktopPreferencesStore> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DesktopPreferences? _cached;

    public DesktopPreferencesStore(string filePath, ILogger<DesktopPreferencesStore> logger)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        ArgumentNullException.ThrowIfNull(logger);
        _filePath = Path.GetFullPath(filePath);
        _logger = logger;
    }

    public async Task<DesktopPreferences> GetAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cached ??= await LoadAsync(cancellationToken).ConfigureAwait(false);
            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetAsync(DesktopPreferences preferences, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(
                new PreferencesFile(new NotificationsSection(preferences.NotificationsEnabled)),
                WriteOptions);

            // 先写临时文件再替换，避免写到一半时进程退出留下损坏的文件
            var temporaryPath = _filePath + ".tmp";
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(temporaryPath, _filePath, overwrite: true);
            _cached = preferences;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<DesktopPreferences> LoadAsync(CancellationToken cancellationToken)
    {
        string json;
        try
        {
            json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            return DesktopPreferences.Default;
        }
        catch (DirectoryNotFoundException)
        {
            return DesktopPreferences.Default;
        }
        catch (IOException ex)
        {
            LogReadFailed(ex);
            return DesktopPreferences.Default;
        }
        catch (UnauthorizedAccessException ex)
        {
            LogReadFailed(ex);
            return DesktopPreferences.Default;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("notifications", out var notifications)
                && notifications.ValueKind == JsonValueKind.Object
                && notifications.TryGetProperty("enabled", out var enabled)
                && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return new DesktopPreferences { NotificationsEnabled = enabled.GetBoolean() };
            }

            LogInvalidContent();
            return DesktopPreferences.Default;
        }
        catch (JsonException ex)
        {
            LogReadFailed(ex);
            return DesktopPreferences.Default;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the desktop preferences file; using defaults")]
    private partial void LogReadFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The desktop preferences file has unexpected content; using defaults")]
    private partial void LogInvalidContent();

    private sealed record PreferencesFile(NotificationsSection Notifications);

    private sealed record NotificationsSection(bool Enabled);
}
