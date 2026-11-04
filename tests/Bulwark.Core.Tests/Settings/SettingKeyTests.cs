using Bulwark.Core.Settings;

namespace Bulwark.Core.Tests.Settings;

public sealed class SettingKeyTests
{
    [Theory]
    [InlineData("feature.autostart.guard.mode")]
    [InlineData("storage.events.retention_days")]
    [InlineData("a")]
    [InlineData("a.b-c_d")]
    public void Validate_ValidKey_DoesNotThrow(string key)
    {
        SettingKey.Validate(key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Feature.Mode")]
    [InlineData("has space")]
    [InlineData("ends.with.")]
    [InlineData(".starts")]
    [InlineData("a..b")]
    [InlineData("valid\n")]
    public void Validate_InvalidKey_ThrowsArgumentException(string key)
    {
        Assert.Throws<ArgumentException>(() => SettingKey.Validate(key));
    }

    [Fact]
    public void Validate_Null_ThrowsArgumentException()
    {
        Assert.ThrowsAny<ArgumentException>(() => SettingKey.Validate(null!));
    }
}
