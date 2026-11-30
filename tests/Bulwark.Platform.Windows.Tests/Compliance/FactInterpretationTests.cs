using Bulwark.Platform.Windows.Compliance;

namespace Bulwark.Platform.Windows.Tests.Compliance;

/// <summary>采集类中把原始值转换为事实的纯函数（不做达标判断）。</summary>
public sealed class FactInterpretationTests
{
    [Theory]
    [InlineData(1, null, true)]
    [InlineData(0, "RequireAdmin", false)]
    [InlineData(null, "Off", false)]
    [InlineData(null, "off", false)]
    [InlineData(null, "Warn", true)]
    [InlineData(null, null, null)]
    public void InterpretSmartScreen_PolicyFirstThenExplorer(int? policy, string? explorer, bool? expected) =>
        Assert.Equal(expected, HardeningFactCollector.InterpretSmartScreen(policy, explorer));

    [Theory]
    [InlineData(1, true, 3, true)]
    [InlineData(0, true, 3, false)]
    [InlineData(null, false, null, false)]
    [InlineData(null, true, 4, false)]
    [InlineData(null, true, 3, null)]
    public void InterpretSmb1_ValueThenClientService(int? value, bool serviceExists, int? start, bool? expected) =>
        Assert.Equal(expected, HardeningFactCollector.InterpretSmb1(value, serviceExists, start));

    [Theory]
    [InlineData(@"PC\Bob", true)]
    [InlineData(@"pc\bob", true)]
    [InlineData(@"PC\Alice", false)]
    public void IsMember_ComparesDomainAndNameIgnoringCase(string consoleUser, bool expected) =>
        Assert.Equal(expected, AccountFactCollector.IsMember(consoleUser, [@"PC\Bob", @"PC\Administrator"]));

    [Fact]
    public void IsMember_NobodyLoggedOn_IsNull() =>
        Assert.Null(AccountFactCollector.IsMember(null, [@"PC\Bob"]));

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, "NotConfigured")]
    [InlineData(2, "Allow")]
    [InlineData(4, "Block")]
    [InlineData(7, "7")]
    public void DescribeAction_MapsFirewallActionValues(int? action, string? expected) =>
        Assert.Equal(expected, FirewallFactCollector.DescribeAction(action));
}
