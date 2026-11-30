using System.ServiceProcess;

using Bulwark.Core.Activity;
using Bulwark.Platform.Windows.Activity;
using Bulwark.Platform.Windows.Signing;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Platform.Windows.Tests.Activity;

public sealed class SysmonDetectorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Sha256 = "0DC01A36CC16A739A31F049AC0F64DF6C0F31774838C282D93375165E4567B71";

    [Theory]
    [InlineData("SHA256=" + Sha256, SysmonConfigState.Recommended)]
    [InlineData("SHA256=0dc01a36cc16a739a31f049ac0f64df6c0f31774838c282d93375165e4567b71", SysmonConfigState.Recommended)]
    [InlineData("MD5=00112233445566778899AABBCCDDEEFF,SHA256=" + Sha256, SysmonConfigState.Recommended)]
    [InlineData("SHA256=1111111111111111111111111111111111111111111111111111111111111111", SysmonConfigState.Other)]
    [InlineData("MD5=00112233445566778899AABBCCDDEEFF", SysmonConfigState.Other)]
    [InlineData("", SysmonConfigState.Unknown)]
    [InlineData(null, SysmonConfigState.Unknown)]
    public void CompareConfig_ConfigurationFileHash_ComparesSha256IgnoringCase(string? configurationFileHash, SysmonConfigState expected) =>
        Assert.Equal(expected, SysmonDetector.CompareConfig(configurationFileHash, Sha256));

    [Fact]
    public void CompareConfig_RecommendedFileUnreadable_IsUnknown() =>
        Assert.Equal(SysmonConfigState.Unknown, SysmonDetector.CompareConfig("SHA256=" + Sha256, null));

    [Fact]
    public void GetRecommendedConfigPath_Production_IsUnderProgramFilesBulwarkSysmon()
    {
        var path = SysmonDetector.GetRecommendedConfigPath(isDevelopment: false);

        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bulwark", "sysmon", "bulwark-sysmon.xml"),
            path);
    }

    // CI 和公司电脑上没有 Sysmon（公司电脑不得安装，AGENTS.md §2.3）：应返回 NotInstalled，不抛出
    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task DetectAsync_MachineWithoutSysmon_ReturnsNotInstalled()
    {
        Assert.SkipWhen(SysmonServiceExists(), "Sysmon is installed on this machine");
        var configPath = Path.Combine(AppContext.BaseDirectory, "bulwark-sysmon.xml");
        var detector = new SysmonDetector(new FileSignatureInspector(), configPath, NullLogger<SysmonDetector>.Instance);

        var status = await detector.DetectAsync(Ct);

        Assert.Equal(new SysmonStatus(SysmonState.NotInstalled, null, null, SysmonConfigState.Unknown, configPath), status);
    }

    // 只在已安装 Sysmon（推荐配置）的测试虚拟机中运行：读取最近的事件 1、3 并解析成功
    [Fact]
    [Trait(TestCategories.Key, TestCategories.VmOnly)]
    public async Task SysmonEventReader_InstalledSysmon_ReadsAndParsesRecentEvents()
    {
        TestEnvironment.SkipUnlessElevated();
        Assert.SkipUnless(SysmonServiceExists(), "Sysmon is not installed on this machine");
        var detector = new SysmonDetector(new FileSignatureInspector(), SysmonDetector.GetRecommendedConfigPath(isDevelopment: false), NullLogger<SysmonDetector>.Instance);
        Assert.Equal(SysmonState.Running, (await detector.DetectAsync(Ct)).State);

        var reader = new SysmonEventReader(NullLogger<SysmonEventReader>.Instance);
        var latest = await reader.ReadAsync(null, 1000, Ct);
        Assert.True(latest.LastRecordId > 0);

        // 从最新记录往前 5,000 条开始读，日志中应当已有进程创建和网络连接事件
        var batch = await reader.ReadAsync(Math.Max(0, latest.LastRecordId - 5000), 1000, Ct);
        Assert.NotEmpty(batch.Processes);
        Assert.NotEmpty(batch.Connections);
        Assert.All(batch.Processes, p => Assert.False(string.IsNullOrEmpty(p.Image)));
        Assert.All(batch.Connections, c => Assert.InRange(c.DestinationPort, 0, 65535));
    }

    private static bool SysmonServiceExists()
    {
        var services = ServiceController.GetServices();
        try
        {
            return services.Any(s => s.ServiceName is "Sysmon64" or "Sysmon");
        }
        finally
        {
            foreach (var service in services)
            {
                service.Dispose();
            }
        }
    }
}
