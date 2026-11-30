using System.Globalization;

using Bulwark.Platform.Windows.Compliance;

namespace Bulwark.Platform.Windows.Tests.Compliance;

public sealed class HotfixDatesTests
{
    [Theory]
    [InlineData("4/15/2026", 2026, 4, 15)]
    [InlineData("12/1/2025", 2025, 12, 1)]
    [InlineData("01/09/2024", 2024, 1, 9)]
    [InlineData("20260415", 2026, 4, 15)]
    [InlineData(" 20260415 ", 2026, 4, 15)]
    public void TryParse_DateFormats_ReturnsUtcMidnight(string value, int year, int month, int day)
    {
        Assert.True(HotfixDates.TryParse(value, out var installedOn));

        Assert.Equal(new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero), installedOn);
        Assert.Equal(TimeSpan.Zero, installedOn.Offset);
    }

    [Fact]
    public void TryParse_HexFileTime_ReturnsSameInstant()
    {
        var expected = new DateTimeOffset(2026, 4, 15, 8, 30, 0, TimeSpan.Zero);
        var hex = expected.ToFileTime().ToString("x16", CultureInfo.InvariantCulture);
        Assert.StartsWith("01d", hex, StringComparison.Ordinal);

        Assert.True(HotfixDates.TryParse(hex, out var installedOn));

        Assert.Equal(expected, installedOn);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a date")]
    [InlineData("13/45/2026")]
    [InlineData("2026-04-15")]
    [InlineData("20261345")]
    [InlineData("0000000000000000")]
    [InlineData("zzzzzzzzzzzzzzzz")]
    [InlineData("01d")]
    public void TryParse_Invalid_ReturnsFalse(string? value)
    {
        Assert.False(HotfixDates.TryParse(value, out var installedOn));
        Assert.Equal(default, installedOn);
    }
}
