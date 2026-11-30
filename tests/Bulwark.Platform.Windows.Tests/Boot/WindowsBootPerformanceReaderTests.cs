using System.Diagnostics.Eventing.Reader;

using Bulwark.Core.Boot;
using Bulwark.Platform.Windows.Boot;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;

namespace Bulwark.Platform.Windows.Tests.Boot;

public sealed class WindowsBootPerformanceReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void ToFieldValue_UnspecifiedDateTime_TreatedAsUtc()
    {
        var value = WindowsBootPerformanceReader.ToFieldValue(new DateTime(2026, 11, 30, 1, 2, 3, DateTimeKind.Unspecified));

        Assert.Equal(new DateTimeOffset(2026, 11, 30, 1, 2, 3, TimeSpan.Zero), value);
    }

    [Fact]
    public void ToFieldValue_EmptyStringOrNull_IsDropped()
    {
        Assert.Null(WindowsBootPerformanceReader.ToFieldValue(string.Empty));
        Assert.Null(WindowsBootPerformanceReader.ToFieldValue(null));
        Assert.Equal(42u, WindowsBootPerformanceReader.ToFieldValue(42u));
    }

    [Fact]
    public async Task ReadAsync_CountBelowOne_Throws()
    {
        var reader = new WindowsBootPerformanceReader(NullLogger<WindowsBootPerformanceReader>.Instance);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadAsync(0, Ct));
    }

    // 读取开机性能日志需要管理员或 SYSTEM；打印一条事件 100 和一条 101 的 XML，用来核对字段名（T1.12 §2）
    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task ReadAsync_ThisMachine_ReadsAndPrintsSampleEvents()
    {
        TestEnvironment.SkipUnlessElevated();

        PrintSample(BootEventIds.BootCompleted);
        PrintSample(BootEventIds.Application);

        var reader = new WindowsBootPerformanceReader(NullLogger<WindowsBootPerformanceReader>.Instance);
        IReadOnlyList<BootRecord> boots;
        try
        {
            boots = await reader.ReadAsync(10, Ct);
        }
        catch (BootPerformanceUnavailableException ex)
        {
            Assert.Skip($"Boot performance log unavailable: {ex.Message}");
            return;
        }

        Print($"Read {boots.Count} boot record(s)");
        Assert.True(boots.Count <= 10);
        for (var i = 0; i < boots.Count; i++)
        {
            var boot = boots[i];
            Print(
                $"{boot.BootStartedAt:O} BootTime={boot.BootTimeMs} MainPath={boot.MainPathBootTimeMs} PostBoot={boot.PostBootTimeMs} Degradations={boot.Degradations.Count}");
            Assert.True(boot.BootTimeMs >= 0);
            Assert.Equal(boot.Degradations.OrderByDescending(d => d.DegradationTimeMs), boot.Degradations);
            if (i > 0)
            {
                Assert.True(boots[i - 1].BootStartedAt >= boot.BootStartedAt);
            }
        }
    }

    // 诊断消息需要运行器开启才显示；同时写入测试输出（TRX 中可见）
    private static void Print(string message)
    {
        TestContext.Current.SendDiagnosticMessage(message);
        TestContext.Current.TestOutputHelper?.WriteLine(message);
    }

    private static void PrintSample(int eventId)
    {
        try
        {
            var query = new EventLogQuery(WindowsBootPerformanceReader.LogName, PathType.LogName, $"*[System[(EventID={eventId})]]")
            {
                ReverseDirection = true,
            };
            using var reader = new EventLogReader(query);
            using var record = reader.ReadEvent();
            Print(record is null ? $"No event {eventId} on this machine" : record.ToXml());
        }
        catch (EventLogException ex)
        {
            Print($"Reading event {eventId} failed: {ex.Message}");
        }
    }
}
