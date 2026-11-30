using Bulwark.Core.Activity;

namespace Bulwark.Core.Tests.Activity;

public sealed class SysmonFieldParserTests
{
    private static object?[] ProcessValues(
        object? utcTime = null,
        object? processId = null,
        object? image = null,
        object? commandLine = null,
        object? company = null) =>
    [
        utcTime ?? "2026-11-30 08:15:42.123",
        new Guid("2c8a5b4e-1234-6123-0b00-000000000f00"),
        processId ?? 4321u,
        image ?? @"C:\Windows\System32\notepad.exe",
        commandLine ?? @"""C:\Windows\System32\notepad.exe"" C:\notes.txt",
        @"C:\Users\bob\",
        @"PC\bob",
        "Medium",
        "SHA256=ABCDEF",
        company ?? "Microsoft Corporation",
        "Notepad",
        "{2c8a5b4e-1234-6123-0a00-000000000f00}",
        @"C:\Windows\explorer.exe",
    ];

    private static object?[] NetworkValues(object? initiated = null, object? sourcePort = null, object? destinationPort = null) =>
    [
        "2026-11-30 08:15:42.500",
        "{2c8a5b4e-1234-6123-0b00-000000000f00}",
        "4321",
        @"C:\Program Files\Browser\browser.exe",
        @"PC\bob",
        "tcp",
        initiated ?? "true",
        "192.168.1.10",
        sourcePort ?? (ushort)50123,
        "203.0.113.5",
        "-",
        destinationPort ?? "443",
    ];

    [Fact]
    public void TryParseUtcTime_SysmonFormat_ReturnsUtc()
    {
        Assert.True(SysmonFieldParser.TryParseUtcTime("2026-11-30 08:15:42.123", out var time));

        Assert.Equal(new DateTimeOffset(2026, 11, 30, 8, 15, 42, 123, TimeSpan.Zero), time);
        Assert.Equal(TimeSpan.Zero, time.Offset);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-11-30T08:15:42.123Z")]
    [InlineData("2026-11-30 08:15:42")]
    [InlineData("2026-13-30 08:15:42.123")]
    [InlineData("not a time")]
    public void TryParseUtcTime_InvalidValue_ReturnsFalse(string? value) =>
        Assert.False(SysmonFieldParser.TryParseUtcTime(value, out _));

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("True", true)]
    [InlineData("FALSE", false)]
    public void TryParseBool_TextValue_Parses(string value, bool expected)
    {
        Assert.True(SysmonFieldParser.TryParseBool(value, out var result));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TryParseBool_BooleanObject_Parses()
    {
        Assert.True(SysmonFieldParser.TryParseBool(true, out var result));
        Assert.True(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("yes")]
    public void TryParseBool_InvalidValue_ReturnsFalse(string? value) =>
        Assert.False(SysmonFieldParser.TryParseBool(value, out _));

    [Theory]
    [InlineData("0", 0)]
    [InlineData("443", 443)]
    [InlineData("65535", 65535)]
    public void TryParsePort_TextValue_Parses(string value, int expected)
    {
        Assert.True(SysmonFieldParser.TryParsePort(value, out var port));
        Assert.Equal(expected, port);
    }

    [Fact]
    public void TryParsePort_UInt16Object_Parses()
    {
        Assert.True(SysmonFieldParser.TryParsePort((ushort)8080, out var port));
        Assert.Equal(8080, port);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("65536")]
    [InlineData("80a")]
    [InlineData("1.5")]
    public void TryParsePort_InvalidValue_ReturnsFalse(string? value) =>
        Assert.False(SysmonFieldParser.TryParsePort(value, out _));

    [Fact]
    public void Truncate_LongerThanLimit_KeepsPrefix()
    {
        Assert.Equal("abc", SysmonFieldParser.Truncate("abcdef", 3));
        Assert.Equal("ab", SysmonFieldParser.Truncate("ab", 3));
        Assert.Null(SysmonFieldParser.Truncate(null, 3));
    }

    [Fact]
    public void ParseProcessCreate_ValidValues_MapsAllFields()
    {
        var process = SysmonFieldParser.ParseProcessCreate(77, ProcessValues());

        Assert.NotNull(process);
        Assert.Equal(77, process.RecordId);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 8, 15, 42, 123, TimeSpan.Zero), process.OccurredAt);
        Assert.Equal("{2c8a5b4e-1234-6123-0b00-000000000f00}", process.ProcessGuid);
        Assert.Equal(4321, process.ProcessId);
        Assert.Equal(@"C:\Windows\System32\notepad.exe", process.Image);
        Assert.Equal(@"""C:\Windows\System32\notepad.exe"" C:\notes.txt", process.CommandLine);
        Assert.Equal(@"C:\Users\bob\", process.CurrentDirectory);
        Assert.Equal(@"PC\bob", process.UserName);
        Assert.Equal("Medium", process.IntegrityLevel);
        Assert.Equal("SHA256=ABCDEF", process.Hashes);
        Assert.Equal("Microsoft Corporation", process.Company);
        Assert.Equal("Notepad", process.Description);
        Assert.Equal("{2c8a5b4e-1234-6123-0a00-000000000f00}", process.ParentProcessGuid);
        Assert.Equal(@"C:\Windows\explorer.exe", process.ParentImage);
    }

    [Fact]
    public void ParseProcessCreate_LongStrings_TruncatesCommandLineTo8192AndOthersTo1024()
    {
        var process = SysmonFieldParser.ParseProcessCreate(
            1,
            ProcessValues(image: new string('i', 2000), commandLine: new string('c', 10_000), company: new string('m', 1500)));

        Assert.NotNull(process);
        Assert.Equal(SysmonFieldParser.CommandLineMaxLength, process.CommandLine!.Length);
        Assert.Equal(SysmonFieldParser.DefaultMaxLength, process.Image.Length);
        Assert.Equal(SysmonFieldParser.DefaultMaxLength, process.Company!.Length);
    }

    [Fact]
    public void ParseProcessCreate_DashMeansNoValue_ReturnsNull()
    {
        var process = SysmonFieldParser.ParseProcessCreate(1, ProcessValues(company: "-"));

        Assert.NotNull(process);
        Assert.Null(process.Company);
    }

    [Theory]
    [InlineData("bad time", null, null)]
    [InlineData(null, "-5", null)]
    [InlineData(null, null, "")]
    public void ParseProcessCreate_InvalidRequiredField_ReturnsNull(string? utcTime, string? processId, string? image) =>
        Assert.Null(SysmonFieldParser.ParseProcessCreate(1, ProcessValues(utcTime, processId, image)));

    [Fact]
    public void ParseProcessCreate_TooFewValues_ReturnsNull() =>
        Assert.Null(SysmonFieldParser.ParseProcessCreate(1, ProcessValues()[..5]));

    [Fact]
    public void ParseNetworkConnect_ValidValues_MapsAllFields()
    {
        var connection = SysmonFieldParser.ParseNetworkConnect(78, NetworkValues());

        Assert.NotNull(connection);
        Assert.Equal(78, connection.RecordId);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 8, 15, 42, 500, TimeSpan.Zero), connection.OccurredAt);
        Assert.Equal(4321, connection.ProcessId);
        Assert.Equal(@"C:\Program Files\Browser\browser.exe", connection.Image);
        Assert.Equal(@"PC\bob", connection.UserName);
        Assert.Equal("tcp", connection.Protocol);
        Assert.True(connection.Initiated);
        Assert.Equal("192.168.1.10", connection.SourceIp);
        Assert.Equal(50123, connection.SourcePort);
        Assert.Equal("203.0.113.5", connection.DestinationIp);
        Assert.Null(connection.DestinationHostname);
        Assert.Equal(443, connection.DestinationPort);
    }

    [Theory]
    [InlineData("maybe", null, null)]
    [InlineData(null, "70000", null)]
    [InlineData(null, null, "https")]
    public void ParseNetworkConnect_InvalidField_ReturnsNull(string? initiated, string? sourcePort, string? destinationPort) =>
        Assert.Null(SysmonFieldParser.ParseNetworkConnect(1, NetworkValues(initiated, sourcePort, destinationPort)));
}
