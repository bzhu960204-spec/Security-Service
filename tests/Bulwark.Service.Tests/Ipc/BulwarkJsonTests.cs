using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Ipc;

namespace Bulwark.Service.Tests.Ipc;

public sealed class BulwarkJsonTests
{
    private enum Sample
    {
        FirstValue,
    }

    private sealed record Holder(Sample Value);

    [Fact]
    public void Options_Serialize_UsesCamelCaseAndIso8601()
    {
        var info = new ServerInfo
        {
            ProductVersion = "1.0.0",
            ApiVersion = 1,
            Environment = "Development",
            StartedAtUtc = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            UptimeSeconds = 7,
        };

        var json = JsonSerializer.Serialize(info, BulwarkJson.Options);

        Assert.Contains("\"productVersion\":\"1.0.0\"", json, StringComparison.Ordinal);
        Assert.Contains("\"startedAtUtc\":\"2026-01-02T03:04:05+00:00\"", json, StringComparison.Ordinal);
        Assert.Contains("\"uptimeSeconds\":7", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Options_SerializeEnum_WritesString() =>
        Assert.Equal("{\"value\":\"FirstValue\"}", JsonSerializer.Serialize(new Holder(Sample.FirstValue), BulwarkJson.Options));

    [Fact]
    public void Options_Always_IsReadOnly() =>
        Assert.True(BulwarkJson.Options.IsReadOnly);

    [Fact]
    public void CreateFormatter_Always_ConfiguresCamelCaseAndStringEnums()
    {
        var formatter = BulwarkJson.CreateFormatter();

        Assert.Equal(JsonNamingPolicy.CamelCase, formatter.JsonSerializerOptions.PropertyNamingPolicy);
        Assert.Contains(formatter.JsonSerializerOptions.Converters, c => c.GetType().Name.StartsWith("JsonStringEnumConverter", StringComparison.Ordinal));
    }
}
