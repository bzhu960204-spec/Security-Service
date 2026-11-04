using Bulwark.Core.Safety;

namespace Bulwark.Core.Tests.Safety;

public sealed class FeatureIdTests
{
    [Theory]
    [InlineData("autostart.guard")]
    [InlineData("system.panic")]
    [InlineData("a")]
    [InlineData("feature1.sub_name.other-name")]
    public void Constructor_ValidValue_KeepsValue(string value)
    {
        var id = new FeatureId(value);

        Assert.Equal(value, id.Value);
        Assert.Equal(value, id.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Autostart.guard")]
    [InlineData("has space")]
    [InlineData("ends.with.")]
    [InlineData(".starts")]
    [InlineData("a..b")]
    [InlineData("a_b.c")]
    [InlineData("valid\n")]
    public void Constructor_InvalidValue_ThrowsArgumentException(string value)
    {
        Assert.Throws<ArgumentException>(() => new FeatureId(value));
    }

    [Fact]
    public void Constructor_Null_ThrowsArgumentException()
    {
        Assert.ThrowsAny<ArgumentException>(() => new FeatureId(null!));
    }
}
