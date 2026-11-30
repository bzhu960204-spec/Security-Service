using Bulwark.Platform.Windows.Autostart;

namespace Bulwark.Platform.Windows.Tests.Autostart;

public sealed class StartupApprovedTests
{
    [Theory]
    [InlineData(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x06, 0, 0, 0 })]
    [InlineData(new byte[] { 0x00 })]
    public void IsEnabled_EvenFirstByte_True(byte[] data) => Assert.True(StartupApproved.IsEnabled(data));

    [Theory]
    [InlineData(new byte[] { 0x03, 0, 0, 0, 0x5A, 0x1B, 0, 0, 0, 0, 0, 0 })]
    [InlineData(new byte[] { 0x01 })]
    [InlineData(new byte[] { 0x07 })]
    public void IsEnabled_OddFirstByte_False(byte[] data) => Assert.False(StartupApproved.IsEnabled(data));

    [Fact]
    public void IsEnabled_ValueMissing_True() => Assert.True(StartupApproved.IsEnabled(null));

    [Fact]
    public void IsEnabled_EmptyOrWrongType_TreatedAsMissing()
    {
        Assert.True(StartupApproved.IsEnabled(Array.Empty<byte>()));
        Assert.True(StartupApproved.IsEnabled(3));
        Assert.True(StartupApproved.IsEnabled("03"));
    }
}
