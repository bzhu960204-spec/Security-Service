using System.IO;

using Bulwark.Contracts;
using Bulwark.Desktop.AdminCommands;
using Bulwark.Testing;

namespace Bulwark.Desktop.Tests.AdminCommands;

public sealed class AdminCommandBuilderTests : IDisposable
{
    private readonly TempDirectory _temp = TempDirectory.Create();

    public void Dispose() => _temp.Dispose();

    private static AdminCommandRequest Request(AdminCommand command) => new() { Command = command };

    [Fact]
    public void Build_Panic_ReturnsPanicWithFixedReason()
    {
        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.Panic), null);

        Assert.Equal(["panic", "--reason", "界面触发"], arguments);
    }

    [Fact]
    public void Build_SetFeatureMode_ReturnsFeatureSetModeWithEnumName()
    {
        var arguments = AdminCommandBuilder.Build(
            Request(AdminCommand.SetFeatureMode) with { Feature = "autostart.guard", Mode = FeatureMode.Enforce },
            null);

        Assert.Equal(["feature", "set-mode", "autostart.guard", "Enforce"], arguments);
    }

    [Fact]
    public void Build_RestartFeature_ReturnsFeatureRestart()
    {
        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.RestartFeature) with { Feature = "defender.monitor" }, null);

        Assert.Equal(["feature", "restart", "defender.monitor"], arguments);
    }

    [Fact]
    public void Build_DefenderCustomScan_ReturnsDefenderScanCustomWithPathAsSingleArgument()
    {
        // Windows 路径中不能出现双引号；用空格和单引号验证“作为单个参数”
        var path = Path.Combine(_temp.Path, "my 'scan' folder");
        Directory.CreateDirectory(path);

        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), path);

        Assert.Equal(["defender", "scan", "--custom", path], arguments);
    }

    [Fact]
    public void Build_ComplianceFix_ReturnsComplianceFix()
    {
        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.ComplianceFix) with { CheckId = "firewall.profiles" }, null);

        Assert.Equal(["compliance", "fix", "firewall.profiles"], arguments);
    }

    [Fact]
    public void Build_RevertMutation_ReturnsMutationRevertWithInvariantId()
    {
        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.RevertMutation) with { MutationId = 1234567 }, null);

        Assert.Equal(["mutation", "revert", "1234567"], arguments);
    }

    [Fact]
    public void Build_AllowAutostartChange_ReturnsAutostartAllow()
    {
        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.AllowAutostartChange) with { ChangeId = 9007199254740991 }, null);

        Assert.Equal(["autostart", "allow", "9007199254740991"], arguments);
    }

    public static TheoryData<AdminCommandRequest> ExtraOrMissingFields => new()
    {
        Request(AdminCommand.Panic) with { Feature = "autostart.guard" },
        Request(AdminCommand.Panic) with { MutationId = 1 },
        Request(AdminCommand.SetFeatureMode) with { Feature = "autostart.guard" },
        Request(AdminCommand.SetFeatureMode) with { Mode = FeatureMode.Audit },
        Request(AdminCommand.SetFeatureMode) with { Feature = "autostart.guard", Mode = FeatureMode.Audit, CheckId = "x" },
        Request(AdminCommand.RestartFeature),
        Request(AdminCommand.RestartFeature) with { Feature = "autostart.guard", Mode = FeatureMode.Audit },
        Request(AdminCommand.DefenderCustomScan) with { Feature = "x" },
        Request(AdminCommand.DefenderCustomScan) with { ChangeId = 1 },
        Request(AdminCommand.ComplianceFix),
        Request(AdminCommand.ComplianceFix) with { CheckId = "firewall.profiles", Feature = "firewall.profiles" },
        Request(AdminCommand.RevertMutation),
        Request(AdminCommand.RevertMutation) with { MutationId = 1, ChangeId = 1 },
        Request(AdminCommand.AllowAutostartChange) with { MutationId = 1 },
        Request(AdminCommand.AllowAutostartChange) with { ChangeId = 1, CheckId = "a" },
    };

    [Theory]
    [MemberData(nameof(ExtraOrMissingFields))]
    public void Build_ExtraOrMissingFields_Throws(AdminCommandRequest request)
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(request, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("auto start")]
    [InlineData("autostart..guard")]
    [InlineData("..")]
    [InlineData("Autostart.guard")]
    [InlineData("AUTOSTART")]
    [InlineData("--dev")]
    [InlineData("-x")]
    [InlineData(".autostart")]
    [InlineData("autostart.")]
    [InlineData("autostart.guard\n")]
    [InlineData("autostart/guard")]
    [InlineData("autostart\\guard")]
    [InlineData("autostart.guard;calc")]
    [InlineData("autostart.guard\"")]
    [InlineData("ａutostart")]
    public void Build_InvalidFeature_Throws(string feature)
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.RestartFeature) with { Feature = feature }, null));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(
            Request(AdminCommand.SetFeatureMode) with { Feature = feature, Mode = FeatureMode.Audit },
            null));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.ComplianceFix) with { CheckId = feature }, null));
    }

    [Fact]
    public void Build_FeatureLongerThan64Characters_Throws()
    {
        var atLimit = new string('a', 64);
        var overLimit = new string('a', 65);

        Assert.Equal(atLimit, AdminCommandBuilder.Build(Request(AdminCommand.RestartFeature) with { Feature = atLimit }, null)[2]);
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.RestartFeature) with { Feature = overLimit }, null));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.ComplianceFix) with { CheckId = overLimit }, null));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("0")]
    [InlineData("x.y_z-1")]
    [InlineData("defender.monitor.sub_item")]
    public void Build_ValidFeature_IsPassedThrough(string feature)
    {
        var arguments = AdminCommandBuilder.Build(Request(AdminCommand.RestartFeature) with { Feature = feature }, null);

        Assert.Equal(feature, arguments[2]);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    [InlineData(9007199254740992L)]
    [InlineData(long.MaxValue)]
    public void Build_IdOutOfRange_Throws(long id)
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.RevertMutation) with { MutationId = id }, null));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.AllowAutostartChange) with { ChangeId = id }, null));
    }

    [Fact]
    public void Build_IdOne_IsAccepted()
    {
        Assert.Equal("1", AdminCommandBuilder.Build(Request(AdminCommand.RevertMutation) with { MutationId = 1 }, null)[2]);
    }

    [Fact]
    public void Build_UndefinedModeOrCommand_Throws()
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(
            Request(AdminCommand.SetFeatureMode) with { Feature = "autostart.guard", Mode = (FeatureMode)99 },
            null));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request((AdminCommand)99), null));
    }

    [Fact]
    public void Build_CustomScanPathForOtherCommand_Throws()
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.Panic), _temp.Path));
    }

    [Fact]
    public void Build_DefenderCustomScanWithoutPath_Throws()
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), null));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), string.Empty));
    }

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\folder")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData(@"\\.\C:\Windows")]
    [InlineData(@"\??\C:\Windows")]
    [InlineData(@"\??\UNC\server\share")]
    [InlineData(@"\\?\UNC\server\share")]
    [InlineData("Windows")]
    [InlineData(@"..\Windows")]
    [InlineData(@"C:Windows")]
    [InlineData(@"\Windows")]
    [InlineData("C:/Windows")]
    public void Build_UnsupportedOrRelativeScanPath_Throws(string path)
    {
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), path));
    }

    [Fact]
    public void Build_ScanPathThatNeedsNormalization_Throws()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, "sub"));
        var path = Path.Combine(_temp.Path, "sub", "..", "sub");

        Assert.True(Directory.Exists(path));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), path));
    }

    [Fact]
    public void Build_ScanPathLongerThan260Characters_Throws()
    {
        var path = Path.Combine(_temp.Path, new string('a', 261 - _temp.Path.Length));

        Assert.True(path.Length > 260);
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), path));
    }

    [Fact]
    public void Build_ScanPathThatDoesNotExistOrIsAFile_Throws()
    {
        var missing = Path.Combine(_temp.Path, "missing");
        var file = Path.Combine(_temp.Path, "file.txt");
        File.WriteAllText(file, "x");

        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), missing));
        Assert.ThrowsAny<ArgumentException>(() => AdminCommandBuilder.Build(Request(AdminCommand.DefenderCustomScan), file));
    }
}
