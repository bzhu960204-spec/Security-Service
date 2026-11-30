using System.Management;

using Bulwark.Core.Defender;
using Bulwark.Platform.Windows.Defender;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Platform.Windows.Tests.Defender;

public sealed class WmiDefenderClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static WmiDefenderClient CreateClient() => new(NullLogger<WmiDefenderClient>.Instance);

    private static Dictionary<string, object?> Detection(long id, string? dmtfTime, byte status = 3, string[]? resources = null) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ThreatID"] = id,
        ["InitialDetectionTime"] = dmtfTime,
        ["ThreatStatusID"] = status,
        ["Resources"] = resources ?? [@"file:_C:\Users\test\eicar.com"],
    };

    private static Dictionary<string, object?> Threat(long id, string name, byte severity, bool active) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ThreatID"] = id,
        ["ThreatName"] = name,
        ["SeverityID"] = severity,
        ["IsActive"] = active,
    };

    private static string Dmtf(int minute) =>
        ManagementDateTimeConverter.ToDmtfDateTime(new DateTime(2026, 11, 30, 8, minute, 0, DateTimeKind.Utc).ToLocalTime());

    [Fact]
    public void Combine_DetectionsAndThreats_JoinsByThreatIdNewestFirst()
    {
        var result = WmiDefenderClient.Combine(
            [Detection(1, Dmtf(0)), Detection(2, Dmtf(5), status: 1)],
            [Threat(1, "Virus:DOS/EICAR_Test_File", 5, false), Threat(2, "Trojan:Win32/Test", 4, true)]);

        Assert.Collection(
            result,
            newest =>
            {
                Assert.Equal(2, newest.ThreatId);
                Assert.Equal("Trojan:Win32/Test", newest.ThreatName);
                Assert.Equal(4, newest.SeverityId);
                Assert.True(newest.IsActive);
                Assert.Equal("已检测到", newest.ActionTaken);
                Assert.Equal(new DateTimeOffset(2026, 11, 30, 8, 5, 0, TimeSpan.Zero), newest.DetectedAt);
            },
            oldest =>
            {
                Assert.Equal(1, oldest.ThreatId);
                Assert.Equal("已隔离", oldest.ActionTaken);
                Assert.False(oldest.IsActive);
            });
    }

    [Fact]
    public void Combine_MissingThreatOrTime_UsesPlaceholderOrSkips()
    {
        var result = WmiDefenderClient.Combine([Detection(9, Dmtf(1)), Detection(10, null)], []);

        var threat = Assert.Single(result);
        Assert.Equal(9, threat.ThreatId);
        Assert.Equal("未知威胁", threat.ThreatName);
        Assert.Equal(0, threat.SeverityId);
        Assert.False(threat.IsActive);
    }

    [Fact]
    public void Combine_ManyDetectionsAndResources_AreCapped()
    {
        var detections = Enumerable.Range(0, 250)
            .Select(i => Detection(i, Dmtf(i % 60), resources: [.. Enumerable.Range(0, 30).Select(r => $"file:_C:\\f{r}")]))
            .ToList();

        var result = WmiDefenderClient.Combine(detections, []);

        Assert.Equal(WmiDefenderClient.MaxThreats, result.Count);
        Assert.All(result, t => Assert.Equal(DefenderThreat.MaxResources, t.Resources.Count));
        Assert.Equal(result.OrderByDescending(t => t.DetectedAt).Select(t => t.DetectedAt), result.Select(t => t.DetectedAt));
    }

    [Theory]
    [InlineData(2, "已清除")]
    [InlineData(6, "已阻止")]
    [InlineData(105, "已放弃")]
    [InlineData(200, "状态代码 200")]
    public void DescribeThreatStatus_KnownAndUnknownValues_AreTranslated(int status, string expected) =>
        Assert.Equal(expected, WmiDefenderClient.DescribeThreatStatus(status));

    // 只读：读取本机 Defender 状态。Defender 不可用（例如被第三方杀软替代）时 Available == false 也算通过
    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task GetStatusAsync_ThisMachine_ReturnsWithoutThrowing()
    {
        var status = await CreateClient().GetStatusAsync(Ct);

        if (status.Available)
        {
            Assert.Null(status.UnavailableReason);
        }
        else
        {
            Assert.False(string.IsNullOrEmpty(status.UnavailableReason));
        }
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task GetThreatsAsync_ThisMachine_ReturnsWithoutThrowing()
    {
        var threats = await CreateClient().GetThreatsAsync(Ct);

        Assert.True(threats.Count <= WmiDefenderClient.MaxThreats);
        Assert.Equal(threats.OrderByDescending(t => t.DetectedAt).Select(t => t.DetectedAt), threats.Select(t => t.DetectedAt));
    }

    // 真实发起扫描 / 更新病毒库：只在可还原的测试虚拟机中运行（AGENTS.md §6.3）
    [Fact]
    [Trait(TestCategories.Key, TestCategories.VmOnly)]
    public async Task RunScanAsync_QuickScanOnVm_StartsAndCompletes()
    {
        var client = CreateClient();
        var before = await client.GetStatusAsync(Ct);
        Assert.True(before.Available, "Defender must be available on the test VM.");

        await client.RunScanAsync(DefenderScanKind.Quick, null, Ct);

        var after = await client.GetStatusAsync(Ct);
        Assert.NotNull(after.QuickScanEndTime);
        Assert.True(before.QuickScanEndTime is null || after.QuickScanEndTime > before.QuickScanEndTime);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.VmOnly)]
    public async Task RunSignatureUpdateAsync_OnVm_Completes()
    {
        var client = CreateClient();
        Assert.True((await client.GetStatusAsync(Ct)).Available, "Defender must be available on the test VM.");

        await client.RunSignatureUpdateAsync(Ct);

        Assert.NotNull((await client.GetStatusAsync(Ct)).SignatureLastUpdated);
    }
}
