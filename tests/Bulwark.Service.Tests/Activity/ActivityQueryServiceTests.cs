using Bulwark.Contracts;
using Bulwark.Core.Activity;
using Bulwark.Service.Activity;
using Bulwark.Service.Ipc;
using Bulwark.Service.Tests.Ipc;

using NSubstitute;

using StreamJsonRpc;

namespace Bulwark.Service.Tests.Activity;

public sealed class ActivityQueryServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IActivityStore _store = Substitute.For<IActivityStore>();
    private readonly ISysmonDetector _detector = Substitute.For<ISysmonDetector>();

    private ActivityQueryService CreateService() => new(_store, _detector);

    private static ProcessActivity Process(long id, string? userName) => new()
    {
        Id = id,
        RecordId = id,
        OccurredAt = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero),
        ProcessGuid = "{g}",
        ProcessId = 100,
        Image = @"C:\Windows\System32\notepad.exe",
        CommandLine = $"notepad.exe --password secret{id}",
        UserName = userName,
    };

    private void StoreReturns(params ProcessActivity[] processes) =>
        _store.QueryProcessesAsync(Arg.Any<ActivityFilter>(), Arg.Any<CancellationToken>()).Returns(processes);

    [Fact]
    public async Task QueryProcessesAsync_StandardUser_SeesOnlyOwnCommandLinesIgnoringCase()
    {
        StoreReturns(
            Process(4, @"TEST\user"),
            Process(3, @"test\USER"),
            Process(2, @"TEST\other"),
            Process(1, null));

        var page = await CreateService().QueryProcessesAsync(new ActivityQuery(), TestCallers.Create(), Ct);

        Assert.Equal(["notepad.exe --password secret4", "notepad.exe --password secret3", null, null], page.Items.Select(i => i.CommandLine));
        Assert.Equal([false, false, true, true], page.Items.Select(i => i.CommandLineRedacted));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task QueryProcessesAsync_ElevatedAdministratorOrSystem_SeesAllCommandLines(bool elevated, bool system)
    {
        StoreReturns(Process(2, @"TEST\other"), Process(1, null));

        var page = await CreateService().QueryProcessesAsync(new ActivityQuery(), TestCallers.Create(elevated: elevated, system: system), Ct);

        Assert.All(page.Items, item => Assert.False(item.CommandLineRedacted));
        Assert.Equal(["notepad.exe --password secret2", "notepad.exe --password secret1"], page.Items.Select(i => i.CommandLine));
    }

    [Fact]
    public async Task QueryProcessesAsync_OwnRecordWithoutCommandLine_IsNotMarkedRedacted()
    {
        StoreReturns(Process(1, @"TEST\user") with { CommandLine = null });

        var page = await CreateService().QueryProcessesAsync(new ActivityQuery(), TestCallers.Create(), Ct);

        var item = Assert.Single(page.Items);
        Assert.Null(item.CommandLine);
        Assert.False(item.CommandLineRedacted);
    }

    [Fact]
    public async Task QueryProcessesAsync_MoreThanLimit_ReturnsNextBeforeIdAndPassesFilter()
    {
        StoreReturns(Process(9, null), Process(8, null), Process(7, null));
        var from = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
        var to = from.AddDays(1);

        var page = await CreateService().QueryProcessesAsync(
            new ActivityQuery { From = from, To = to, ImageContains = "note", BeforeId = 10, Limit = 2 },
            TestCallers.Create(),
            Ct);

        Assert.Equal([9L, 8L], page.Items.Select(i => i.Id));
        Assert.Equal(8, page.NextBeforeId);
        await _store.Received(1).QueryProcessesAsync(new ActivityFilter(from, to, "note", 10, 3), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task QueryConnectionsAsync_LastPage_HasNoNextBeforeId()
    {
        _store.QueryConnectionsAsync(Arg.Any<ActivityFilter>(), Arg.Any<CancellationToken>()).Returns(
        new NetworkActivity[]
        {
            new NetworkActivity
            {
                Id = 5,
                RecordId = 5,
                OccurredAt = DateTimeOffset.UnixEpoch,
                ProcessGuid = "{g}",
                ProcessId = 1,
                Image = @"C:\b.exe",
                Protocol = "tcp",
                Initiated = true,
                SourceIp = "10.0.0.1",
                SourcePort = 50000,
                DestinationIp = "203.0.113.5",
                DestinationPort = 443,
            },
        });

        var page = await CreateService().QueryConnectionsAsync(new ActivityQuery { ImageContains = "" }, Ct);

        var item = Assert.Single(page.Items);
        Assert.Equal("203.0.113.5", item.DestinationIp);
        Assert.True(item.Initiated);
        Assert.Null(page.NextBeforeId);
        await _store.Received(1).QueryConnectionsAsync(new ActivityFilter(null, null, null, null, 101), Arg.Any<CancellationToken>());
    }

    private static ActivityQuery InvalidQuery(string name) => name switch
    {
        "limit-zero" => new ActivityQuery { Limit = 0 },
        "limit-too-large" => new ActivityQuery { Limit = ActivityQuery.MaxLimit + 1 },
        "before-id-zero" => new ActivityQuery { BeforeId = 0 },
        "image-too-long" => new ActivityQuery { ImageContains = new string('a', ActivityQuery.MaxImageContainsLength + 1) },
        "from-after-to" => new ActivityQuery
        {
            From = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
            To = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [InlineData("limit-zero")]
    [InlineData("limit-too-large")]
    [InlineData("before-id-zero")]
    [InlineData("image-too-long")]
    [InlineData("from-after-to")]
    public async Task Query_InvalidQuery_ThrowsInvalidArgumentWithoutQueryingStore(string invalid)
    {
        var query = InvalidQuery(invalid);
        var service = CreateService();

        var processes = await Assert.ThrowsAsync<LocalRpcException>(() => service.QueryProcessesAsync(query, TestCallers.Create(), Ct));
        var connections = await Assert.ThrowsAsync<LocalRpcException>(() => service.QueryConnectionsAsync(query, Ct));

        Assert.Equal(RpcErrorCodes.InvalidArgument, processes.ErrorCode);
        Assert.Equal(RpcErrorCodes.InvalidArgument, connections.ErrorCode);
        Assert.Empty(_store.ReceivedCalls());
    }

    [Fact]
    public async Task Query_MaxLengthImageContainsAndMaxLimit_AreAccepted()
    {
        StoreReturns();

        var page = await CreateService().QueryProcessesAsync(
            new ActivityQuery { ImageContains = new string('a', ActivityQuery.MaxImageContainsLength), Limit = ActivityQuery.MaxLimit },
            TestCallers.Create(),
            Ct);

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task GetStatusAsync_NotInstalled_ReturnsCommandsWithRecommendedConfigPath()
    {
        _detector.DetectAsync(Arg.Any<CancellationToken>()).Returns(new SysmonStatus(
            SysmonState.NotInstalled, null, null, SysmonConfigState.Unknown, @"C:\Program Files\Bulwark\sysmon\bulwark-sysmon.xml"));

        var status = await CreateService().GetStatusAsync(Ct);

        Assert.Equal(SysmonStateValue.NotInstalled, status.State);
        Assert.Equal(SysmonConfigStateValue.Unknown, status.Config);
        Assert.Equal(@"Sysmon64.exe -accepteula -i ""C:\Program Files\Bulwark\sysmon\bulwark-sysmon.xml""", status.InstallCommand);
        Assert.Equal(@"Sysmon64.exe -c ""C:\Program Files\Bulwark\sysmon\bulwark-sysmon.xml""", status.UpdateConfigCommand);
    }

    [Fact]
    public void CanSeeCommandLine_UserNameFallsBackToSid_DoesNotMatchOtherUsers()
    {
        var caller = TestCallers.Create() with { UserName = "S-1-5-21-1-2-3-1001" };

        Assert.False(ActivityQueryService.CanSeeCommandLine(caller, @"TEST\user"));
        Assert.True(ActivityQueryService.CanSeeCommandLine(TestCallers.Create(), @"Test\User"));
    }
}
