using System.IO;
using System.Text;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Desktop.Bridge;
using Bulwark.Desktop.Notifications;
using Bulwark.Ipc;
using Bulwark.Testing;

using Microsoft.Extensions.Logging;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Bulwark.Desktop.Tests.Bridge;

public sealed class BridgeDispatcherTests
{
    private const string Origin = "https://bulwark-ui.example";
    private const string Source = Origin + "/index.html";

    private readonly IUserApi _userApi = Substitute.For<IUserApi>();
    private readonly IBridgeBackend _backend = Substitute.For<IBridgeBackend>();
    private readonly ListLogger<BridgeDispatcher> _logger = new();

    public BridgeDispatcherTests()
    {
        _backend.UserApi.Returns(_userApi);
        _backend.GetShellInfo().Returns(new ShellInfo("0.1.0", "Test", true));
        _userApi.GetServerInfoAsync(Arg.Any<CancellationToken>()).Returns(new ServerInfo
        {
            ProductVersion = "0.1.0",
            ApiVersion = ApiInfo.Version,
            Environment = "Test",
            StartedAtUtc = new DateTimeOffset(2026, 11, 4, 0, 0, 0, TimeSpan.Zero),
            UptimeSeconds = 42,
        });
    }

    private BridgeDispatcher CreateDispatcher(int maxMessageBytes = 64 * 1024) =>
        new(new BridgeOptions(Origin, maxMessageBytes), _backend, _logger);

    private static string Request(string method, string id = "req-1") =>
        JsonSerializer.Serialize(new { type = "request", id, method, @params = new { } });

    // paramsJson 为 null 时不带 params 字段
    private static string RequestWithParams(string method, string? paramsJson) =>
        paramsJson is null
            ? $"{{\"type\":\"request\",\"id\":\"req-1\",\"method\":\"{method}\"}}"
            : $"{{\"type\":\"request\",\"id\":\"req-1\",\"method\":\"{method}\",\"params\":{paramsJson}}}";

    private static JsonElement Parse(string? json)
    {
        Assert.NotNull(json);
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static int ErrorCode(JsonElement response) => response.GetProperty("error").GetProperty("code").GetInt32();

    [Fact]
    public async Task HandleAsync_AllowedOriginAndGetServerInfo_ReturnsResultWithMatchingId()
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getServerInfo"), CancellationToken.None));

        Assert.Equal("response", response.GetProperty("type").GetString());
        Assert.Equal("req-1", response.GetProperty("id").GetString());
        Assert.Equal("0.1.0", response.GetProperty("result").GetProperty("productVersion").GetString());
        Assert.Equal(42, response.GetProperty("result").GetProperty("uptimeSeconds").GetInt64());
        Assert.False(response.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task HandleAsync_GetSafetyStatus_ReturnsCeilingAsString()
    {
        _userApi.GetSafetyStatusAsync(Arg.Any<CancellationToken>()).Returns(new SafetyStatus
        {
            Ceiling = SafetyCeiling.ObserveOnly,
            Sources = [new SafetySource { Name = "Baseline", Ceiling = SafetyCeiling.ObserveOnly, Detail = "默认基线" }],
            PanicInProgress = false,
            DegradedMode = false,
        });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getSafetyStatus"), CancellationToken.None));

        var result = response.GetProperty("result");
        Assert.Equal("ObserveOnly", result.GetProperty("ceiling").GetString());
        Assert.Equal("Baseline", result.GetProperty("sources")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task HandleAsync_ShellGetInfo_ReturnsShellInfoInCamelCase()
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("shell.getInfo"), CancellationToken.None));

        var result = response.GetProperty("result");
        Assert.Equal("0.1.0", result.GetProperty("desktopVersion").GetString());
        Assert.Equal("Test", result.GetProperty("environment").GetString());
        Assert.True(result.GetProperty("connected").GetBoolean());
    }

    [Theory]
    [InlineData("https://bulwark-ui.example/index.html")]
    [InlineData("https://bulwark-ui.example/other/page?x=1#frag")]
    [InlineData("https://bulwark-ui.example")]
    [InlineData("HTTPS://BULWARK-UI.EXAMPLE/index.html")]
    [InlineData("https://bulwark-ui.example:443/index.html")]
    public async Task HandleAsync_SameOriginDifferentPathOrCase_IsHandled(string source)
    {
        var response = await CreateDispatcher().HandleAsync(source, Request("shell.getInfo"), CancellationToken.None);

        Assert.NotNull(response);
    }

    [Theory]
    [InlineData("https://evil.example/index.html")]
    [InlineData("https://bulwark-ui.example.evil.com/index.html")]
    [InlineData("https://bulwark-ui.example@evil.com/index.html")]
    [InlineData("http://bulwark-ui.example/index.html")]
    [InlineData("https://bulwark-ui.example:8443/index.html")]
    [InlineData("http://localhost:5173/")]
    [InlineData("not a uri")]
    [InlineData("")]
    [InlineData("/index.html")]
    public async Task HandleAsync_OtherOrUnparsableOrigin_ReturnsNullAndLogsWarning(string source)
    {
        var response = await CreateDispatcher().HandleAsync(source, Request("shell.getInfo"), CancellationToken.None);

        Assert.Null(response);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
        _backend.DidNotReceive().GetShellInfo();
    }

    [Fact]
    public async Task HandleAsync_DevelopmentOrigin_IsAcceptedOnlyWhenConfigured()
    {
        var dispatcher = new BridgeDispatcher(new BridgeOptions("http://localhost:5173"), _backend, _logger);

        var allowed = await dispatcher.HandleAsync("http://localhost:5173/", Request("shell.getInfo"), CancellationToken.None);
        var rejected = await dispatcher.HandleAsync(Source, Request("shell.getInfo"), CancellationToken.None);

        Assert.NotNull(allowed);
        Assert.Null(rejected);
    }

    [Fact]
    public async Task HandleAsync_MessageExactlyAtLimit_IsHandled()
    {
        var message = PadToBytes(64 * 1024);

        var response = await CreateDispatcher().HandleAsync(Source, message, CancellationToken.None);

        Assert.Equal(64 * 1024, Encoding.UTF8.GetByteCount(message));
        Assert.NotNull(response);
    }

    [Fact]
    public async Task HandleAsync_MessageOneByteOverLimit_ReturnsNullAndLogsWarning()
    {
        var message = PadToBytes(64 * 1024 + 1);

        var response = await CreateDispatcher().HandleAsync(Source, message, CancellationToken.None);

        Assert.Null(response);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task HandleAsync_MultiByteMessageOverLimitInBytes_ReturnsNull()
    {
        var message = "{\"type\":\"request\",\"id\":\"1\",\"method\":\"shell.getInfo\",\"pad\":\"" + new string('壁', 20) + "\"}";

        var response = await CreateDispatcher(maxMessageBytes: 100).HandleAsync(Source, message, CancellationToken.None);

        Assert.True(message.Length < 100);
        Assert.True(Encoding.UTF8.GetByteCount(message) > 100);
        Assert.Null(response);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("\"request\"")]
    [InlineData("{\"type\":\"request\",\"method\":\"shell.getInfo\"}")]
    [InlineData("{\"type\":\"request\",\"id\":1,\"method\":\"shell.getInfo\"}")]
    [InlineData("{\"type\":\"request\",\"id\":\"\",\"method\":\"shell.getInfo\"}")]
    [InlineData("{\"type\":\"response\",\"id\":\"1\",\"method\":\"shell.getInfo\"}")]
    [InlineData("{\"type\":\"event\",\"id\":\"1\",\"method\":\"shell.getInfo\"}")]
    [InlineData("{\"id\":\"1\",\"method\":\"shell.getInfo\"}")]
    [InlineData("{\"type\":1,\"id\":\"1\",\"method\":\"shell.getInfo\"}")]
    public async Task HandleAsync_InvalidMessage_ReturnsNullAndLogsWarning(string message)
    {
        var response = await CreateDispatcher().HandleAsync(Source, message, CancellationToken.None);

        Assert.Null(response);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Warning);
        _backend.DidNotReceive().GetShellInfo();
    }

    [Theory]
    [InlineData("admin.anything")]
    [InlineData("admin.setFeatureMode")]
    [InlineData("admin.panic")]
    [InlineData("user.unknown")]
    [InlineData("user.whoAmI")]
    [InlineData("admin.remediateCompliance")]
    [InlineData("user.runComplianceCheck ")]
    [InlineData("user.getServerInfo ")]
    [InlineData("USER.GETSERVERINFO")]
    [InlineData("shell.runadmincommand")]
    [InlineData("")]
    public async Task HandleAsync_MethodNotOnWhitelist_ReturnsMethodNotAllowed(string method)
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request(method), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.MethodNotAllowed, ErrorCode(response));
        Assert.Equal("req-1", response.GetProperty("id").GetString());
        await _userApi.DidNotReceive().WhoAmIAsync(Arg.Any<CancellationToken>());
        await _userApi.DidNotReceive().GetServerInfoAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_MissingMethod_ReturnsMethodNotAllowed()
    {
        const string message = "{\"type\":\"request\",\"id\":\"9\"}";

        var response = Parse(await CreateDispatcher().HandleAsync(Source, message, CancellationToken.None));

        Assert.Equal(RpcErrorCodes.MethodNotAllowed, ErrorCode(response));
    }

    [Fact]
    public async Task HandleAsync_UserMethodWhileDisconnected_ReturnsServiceUnavailable()
    {
        _backend.UserApi.Returns((IUserApi?)null);

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getServerInfo"), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.ServiceUnavailable, ErrorCode(response));
        Assert.Equal("无法连接壁垒服务", response.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task HandleAsync_ShellMethodWhileDisconnected_StillWorks()
    {
        _backend.UserApi.Returns((IUserApi?)null);
        _backend.GetShellInfo().Returns(new ShellInfo("0.1.0", "Test", false));

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("shell.getInfo"), CancellationToken.None));

        Assert.False(response.GetProperty("result").GetProperty("connected").GetBoolean());
    }

    [Fact]
    public async Task HandleAsync_BackendThrowsRpcException_ReturnsCodeMessageAndCorrelationIdUnchanged()
    {
        _userApi.GetServerInfoAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.AccessDenied, "拒绝访问", "corr-7"));

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getServerInfo"), CancellationToken.None));

        var error = response.GetProperty("error");
        Assert.Equal(RpcErrorCodes.AccessDenied, error.GetProperty("code").GetInt32());
        Assert.Equal("拒绝访问", error.GetProperty("message").GetString());
        Assert.Equal("corr-7", error.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task HandleAsync_BackendThrowsUnexpectedException_ReturnsInternalErrorWithoutLeakingMessage()
    {
        _userApi.GetServerInfoAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("secret-detail-123"));

        var json = await CreateDispatcher().HandleAsync(Source, Request("user.getServerInfo"), CancellationToken.None);

        var response = Parse(json);
        Assert.Equal(RpcErrorCodes.InternalError, ErrorCode(response));
        Assert.Equal("界面外壳内部错误", response.GetProperty("error").GetProperty("message").GetString());
        Assert.DoesNotContain("secret-detail-123", json, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", json, StringComparison.Ordinal);
        Assert.Contains(_logger.Entries, e => e.Level == LogLevel.Error && e.Exception is InvalidOperationException);
    }

    [Fact]
    public async Task HandleAsync_CancelledByCaller_PropagatesCancellation()
    {
        using var cts = new CancellationTokenSource();
        _userApi.GetServerInfoAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException(cts.Token));
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateDispatcher().HandleAsync(Source, Request("user.getServerInfo"), cts.Token));
    }

    [Fact]
    public void CreateEvent_ConnectionChanged_ProducesEventMessage()
    {
        var json = CreateDispatcher().CreateEvent("connection.changed", new { Connected = false, Reason = "版本不一致" });

        var message = Parse(json);
        Assert.Equal("event", message.GetProperty("type").GetString());
        Assert.Equal("connection.changed", message.GetProperty("name").GetString());
        Assert.False(message.GetProperty("payload").GetProperty("connected").GetBoolean());
        Assert.Equal("版本不一致", message.GetProperty("payload").GetProperty("reason").GetString());
    }

    [Fact]
    public void Constructor_InvalidAllowedOrigin_Throws()
    {
        Assert.Throws<ArgumentException>(() => new BridgeDispatcher(new BridgeOptions("not a uri"), _backend, _logger));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task HandleAsync_NoParamsMethodWithMissingNullOrEmptyParams_IsHandled(string? paramsJson)
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("user.getServerInfo", paramsJson), CancellationToken.None));

        Assert.Equal("0.1.0", response.GetProperty("result").GetProperty("productVersion").GetString());
    }

    [Theory]
    [InlineData("user.getServerInfo", "{\"x\":1}")]
    [InlineData("user.getSafetyStatus", "{\"limit\":10}")]
    [InlineData("user.getFeatures", "[]")]
    [InlineData("user.getFeatures", "1")]
    [InlineData("shell.getInfo", "\"x\"")]
    [InlineData("shell.getInfo", "true")]
    [InlineData("user.getComplianceReport", "{\"x\":1}")]
    [InlineData("user.getComplianceReport", "[]")]
    [InlineData("user.runComplianceCheck", "{\"checkId\":\"defender.realtime\"}")]
    [InlineData("user.runComplianceCheck", "1")]
    [InlineData("user.getDefenderStatus", "{\"x\":1}")]
    [InlineData("user.getDefenderThreats", "{\"includeResources\":true}")]
    [InlineData("user.updateDefenderSignatures", "{\"force\":true}")]
    public async Task HandleAsync_NoParamsMethodWithNonEmptyParams_ReturnsInvalidArgument(string method, string paramsJson)
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams(method, paramsJson), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ErrorCode(response));
        Assert.Equal("req-1", response.GetProperty("id").GetString());
        Assert.Empty(_userApi.ReceivedCalls());
        _backend.DidNotReceive().GetShellInfo();
    }

    [Fact]
    public async Task HandleAsync_GetComplianceReport_ForwardsToUserApiAndReturnsEnumsAsStrings()
    {
        _userApi.GetComplianceReportAsync(Arg.Any<CancellationToken>()).Returns(new ComplianceReportInfo
        {
            CollectedAt = new DateTimeOffset(2026, 11, 30, 1, 0, 0, TimeSpan.Zero),
            Overall = ComplianceStatusValue.Fail,
            Checks =
            [
                new ComplianceCheckInfo
                {
                    Id = "firewall.profiles",
                    Title = "防火墙（域 / 专用 / 公用）",
                    Category = ComplianceCategoryValue.Firewall,
                    Severity = ComplianceSeverityValue.High,
                    Status = ComplianceStatusValue.Fail,
                    Detail = "公用配置文件已关闭",
                    Recommendation = "开启全部防火墙配置文件",
                    RemediationId = "firewall.enable-profiles",
                },
            ],
        });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getComplianceReport"), CancellationToken.None));

        var result = response.GetProperty("result");
        Assert.Equal("Fail", result.GetProperty("overall").GetString());
        Assert.Equal("Firewall", result.GetProperty("checks")[0].GetProperty("category").GetString());
        Assert.Equal("firewall.enable-profiles", result.GetProperty("checks")[0].GetProperty("remediationId").GetString());
        await _userApi.Received(1).GetComplianceReportAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetComplianceReportNeverRun_ReturnsNullResult()
    {
        _userApi.GetComplianceReportAsync(Arg.Any<CancellationToken>()).Returns((ComplianceReportInfo?)null);

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getComplianceReport"), CancellationToken.None));

        Assert.Equal(JsonValueKind.Null, response.GetProperty("result").ValueKind);
        Assert.False(response.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task HandleAsync_RunComplianceCheck_ForwardsToUserApi()
    {
        _userApi.RunComplianceCheckAsync(Arg.Any<CancellationToken>()).Returns(new ComplianceReportInfo
        {
            CollectedAt = new DateTimeOffset(2026, 11, 30, 1, 0, 0, TimeSpan.Zero),
            Overall = ComplianceStatusValue.Pass,
            Checks = [],
        });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.runComplianceCheck"), CancellationToken.None));

        Assert.Equal("Pass", response.GetProperty("result").GetProperty("overall").GetString());
        await _userApi.Received(1).RunComplianceCheckAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RunComplianceCheckRateLimited_ReturnsServerMessage()
    {
        _userApi.RunComplianceCheckAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.RateLimited, "检查过于频繁，请稍后再试"));

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.runComplianceCheck"), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.RateLimited, ErrorCode(response));
        Assert.Equal("检查过于频繁，请稍后再试", response.GetProperty("error").GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("user.getDefenderStatus")]
    [InlineData("user.getDefenderThreats")]
    [InlineData("user.startDefenderScan")]
    [InlineData("user.updateDefenderSignatures")]
    public void MethodNames_DefenderMethods_AreWhitelisted(string method)
    {
        Assert.Contains(method, CreateDispatcher().MethodNames);
    }

    [Fact]
    public void MethodNames_NeverContainAdminMethods()
    {
        var methods = CreateDispatcher().MethodNames;

        Assert.NotEmpty(methods);
        Assert.All(methods, method =>
        {
            Assert.False(method.StartsWith("admin.", StringComparison.OrdinalIgnoreCase), method);
            Assert.True(
                method.StartsWith("user.", StringComparison.Ordinal) || method.StartsWith("shell.", StringComparison.Ordinal),
                method);
        });
    }

    [Fact]
    public async Task HandleAsync_GetDefenderStatus_ForwardsToUserApi()
    {
        _userApi.GetDefenderStatusAsync(Arg.Any<CancellationToken>()).Returns(new DefenderStatusInfo
        {
            Available = true,
            AmRunningMode = "Normal",
            AntivirusEnabled = true,
            RealTimeProtectionEnabled = true,
            BehaviorMonitorEnabled = false,
            CurrentScan = new DefenderOperationInfo
            {
                Operation = DefenderOperationKind.QuickScan,
                StartedAt = new DateTimeOffset(2026, 11, 30, 1, 0, 0, TimeSpan.Zero),
            },
        });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getDefenderStatus"), CancellationToken.None));

        var result = response.GetProperty("result");
        Assert.Equal("Normal", result.GetProperty("amRunningMode").GetString());
        Assert.Equal("QuickScan", result.GetProperty("currentScan").GetProperty("operation").GetString());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("isTamperProtected").ValueKind);
        await _userApi.Received(1).GetDefenderStatusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetDefenderThreats_ForwardsToUserApi()
    {
        _userApi.GetDefenderThreatsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new DefenderThreatInfo
            {
                ThreatId = 7,
                ThreatName = "Trojan:Win32/Example",
                SeverityId = 4,
                DetectedAt = new DateTimeOffset(2026, 11, 29, 1, 0, 0, TimeSpan.Zero),
                ActionTaken = "已隔离",
                IsActive = false,
            },
        ]);

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getDefenderThreats"), CancellationToken.None));

        var threat = response.GetProperty("result")[0];
        Assert.Equal("Trojan:Win32/Example", threat.GetProperty("threatName").GetString());
        Assert.False(threat.TryGetProperty("resources", out _));
    }

    [Theory]
    [InlineData("{\"kind\":\"Quick\"}", DefenderScanKind.Quick)]
    [InlineData("{\"kind\":\"Full\"}", DefenderScanKind.Full)]
    public async Task HandleAsync_StartDefenderScanWithValidKind_PassesRequestToUserApi(string paramsJson, DefenderScanKind kind)
    {
        _userApi.StartDefenderScanAsync(Arg.Any<StartDefenderScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MutationResult { Disposition = MutationDispositionValue.Applied, MutationId = 3, Message = "已开始扫描" });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("user.startDefenderScan", paramsJson), CancellationToken.None));

        Assert.Equal("Applied", response.GetProperty("result").GetProperty("disposition").GetString());
        await _userApi.Received(1).StartDefenderScanAsync(new StartDefenderScanRequest { Kind = kind }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_UpdateDefenderSignaturesConflict_ReturnsServerMessage()
    {
        _userApi.UpdateDefenderSignaturesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.Conflict, "病毒库正在更新，请等更新结束后再试。"));

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.updateDefenderSignatures"), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.Conflict, ErrorCode(response));
        Assert.Equal("病毒库正在更新，请等更新结束后再试。", response.GetProperty("error").GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("user.queryEvents", null)]
    [InlineData("user.queryEvents", "null")]
    [InlineData("user.queryEvents", "[]")]
    [InlineData("user.queryEvents", "{\"limit\":10,\"extra\":1}")]
    [InlineData("user.queryEvents", "{\"limit\":\"10\"}")]
    [InlineData("user.queryEvents", "{\"minSeverity\":\"Severe\"}")]
    [InlineData("user.queryEvents", "{\"from\":\"yesterday\"}")]
    [InlineData("user.getEventStats", "{}")]
    [InlineData("user.getEventStats", "{\"from\":null}")]
    [InlineData("user.queryMutations", "{\"beforeId\":1.5}")]
    [InlineData("user.queryMutations", "{\"beforeId\":5,\"category\":\"audit\"}")]
    [InlineData("user.getBootPerformance", "{\"count\":\"10\"}")]
    [InlineData("user.getBootPerformance", "{\"count\":10,\"extra\":1}")]
    [InlineData("user.startDefenderScan", null)]
    [InlineData("user.startDefenderScan", "{}")]
    [InlineData("user.startDefenderScan", "{\"kind\":\"Custom\"}")]
    [InlineData("user.startDefenderScan", "{\"kind\":7}")]
    [InlineData("user.startDefenderScan", "{\"kind\":null}")]
    [InlineData("user.startDefenderScan", "{\"kind\":\"Quick\",\"path\":\"C:\\\\\"}")]
    [InlineData("user.queryProcessActivity", "{\"limit\":\"10\"}")]
    [InlineData("user.queryProcessActivity", "{\"limit\":10,\"commandLine\":\"x\"}")]
    [InlineData("user.queryNetworkActivity", "{\"imageContains\":5}")]
    [InlineData("user.queryNetworkActivity", "{\"from\":\"yesterday\"}")]
    [InlineData("shell.runAdminCommand", "{}")]
    [InlineData("shell.runAdminCommand", "{\"command\":\"Uninstall\"}")]
    [InlineData("shell.runAdminCommand", "{\"command\":\"Panic\",\"path\":\"C:\\\\\"}")]
    [InlineData("shell.runAdminCommand", "{\"command\":\"RevertMutation\",\"mutationId\":\"1\"}")]
    public async Task HandleAsync_ParamsMethodWithInvalidParams_ReturnsInvalidArgumentWithoutCallingBackend(string method, string? paramsJson)
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams(method, paramsJson), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ErrorCode(response));
        Assert.Empty(_userApi.ReceivedCalls());
        await _backend.DidNotReceive().RunAdminCommandAsync(Arg.Any<AdminCommandRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_QueryEventsWithValidParams_PassesRequestToUserApi()
    {
        _userApi.QueryEventsAsync(Arg.Any<EventQueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new EventPage { Items = [], NextBeforeId = null });
        const string paramsJson =
            "{\"from\":\"2026-11-01T00:00:00Z\",\"to\":null,\"category\":\"audit\",\"minSeverity\":\"Warning\",\"beforeId\":10,\"limit\":20}";

        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("user.queryEvents", paramsJson), CancellationToken.None));

        Assert.Equal(0, response.GetProperty("result").GetProperty("items").GetArrayLength());
        await _userApi.Received(1).QueryEventsAsync(
            new EventQueryRequest
            {
                From = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
                Category = "audit",
                MinSeverity = EventSeverityLevel.Warning,
                BeforeId = 10,
                Limit = 20,
            },
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetEventStatsAndQueryMutations_PassRequestsToUserApi()
    {
        _userApi.GetEventStatsAsync(Arg.Any<EventStatsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new EventStats { Total = 3, ByCategory = new Dictionary<string, long>(), Info = 1, Warning = 1, Critical = 1 });
        _userApi.QueryMutationsAsync(Arg.Any<MutationQueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new MutationPage { Items = [], NextBeforeId = null });
        var dispatcher = CreateDispatcher();

        var stats = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("user.getEventStats", "{\"from\":\"2026-11-29T00:00:00Z\"}"), CancellationToken.None));
        var mutations = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("user.queryMutations", "{\"beforeId\":7,\"limit\":30}"), CancellationToken.None));

        Assert.Equal(3, stats.GetProperty("result").GetProperty("total").GetInt64());
        Assert.True(mutations.TryGetProperty("result", out _));
        await _userApi.Received(1).GetEventStatsAsync(
            new EventStatsRequest { From = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero) },
            Arg.Any<CancellationToken>());
        await _userApi.Received(1).QueryMutationsAsync(new MutationQueryRequest { BeforeId = 7, Limit = 30 }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetBootPerformance_PassesRequestToUserApi()
    {
        _userApi.GetBootPerformanceAsync(Arg.Any<BootPerformanceRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BootPerformanceInfo { Available = false, UnavailableReason = "需要管理员权限", Boots = [] });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("user.getBootPerformance", "{\"count\":5}"), CancellationToken.None));

        Assert.False(response.GetProperty("result").GetProperty("available").GetBoolean());
        await _userApi.Received(1).GetBootPerformanceAsync(new BootPerformanceRequest { Count = 5 }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetSysmonStatus_ForwardsToUserApi()
    {
        _userApi.GetSysmonStatusAsync(Arg.Any<CancellationToken>()).Returns(new SysmonStatusInfo
        {
            State = SysmonStateValue.NotInstalled,
            Config = SysmonConfigStateValue.Unknown,
            RecommendedConfigPath = @"C:\Program Files\Bulwark\sysmon\bulwark-sysmon.xml",
            InstallCommand = "Sysmon64.exe -accepteula -i \"C:\\Program Files\\Bulwark\\sysmon\\bulwark-sysmon.xml\"",
            UpdateConfigCommand = "Sysmon64.exe -c \"C:\\Program Files\\Bulwark\\sysmon\\bulwark-sysmon.xml\"",
        });

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getSysmonStatus"), CancellationToken.None));

        Assert.Equal("NotInstalled", response.GetProperty("result").GetProperty("state").GetString());
        await _userApi.Received(1).GetSysmonStatusAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_QueryActivity_PassesQueryToUserApi()
    {
        _userApi.QueryProcessActivityAsync(Arg.Any<ActivityQuery>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessActivityPage { Items = [], NextBeforeId = null });
        _userApi.QueryNetworkActivityAsync(Arg.Any<ActivityQuery>(), Arg.Any<CancellationToken>())
            .Returns(new NetworkActivityPage { Items = [], NextBeforeId = null });
        const string paramsJson =
            "{\"from\":\"2026-11-30T00:00:00Z\",\"to\":null,\"imageContains\":\"notepad\",\"beforeId\":10,\"limit\":50}";
        var dispatcher = CreateDispatcher();

        var processes = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("user.queryProcessActivity", paramsJson), CancellationToken.None));
        var connections = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("user.queryNetworkActivity", "{\"limit\":20}"), CancellationToken.None));

        Assert.Equal(0, processes.GetProperty("result").GetProperty("items").GetArrayLength());
        Assert.Equal(0, connections.GetProperty("result").GetProperty("items").GetArrayLength());
        await _userApi.Received(1).QueryProcessActivityAsync(
            new ActivityQuery
            {
                From = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
                ImageContains = "notepad",
                BeforeId = 10,
                Limit = 50,
            },
            Arg.Any<CancellationToken>());
        await _userApi.Received(1).QueryNetworkActivityAsync(new ActivityQuery { Limit = 20 }, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetFeatures_ReturnsFeaturesWithEnumsAsStrings()
    {
        _userApi.GetFeaturesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new FeatureInfo
            {
                Id = "autostart.guard",
                DisplayName = "自启动守护",
                Description = "监控与回滚",
                ConfiguredMode = FeatureMode.Enforce,
                EffectiveMode = FeatureMode.Audit,
                HasRunner = true,
                State = FeatureState.Running,
                ConsecutiveFailures = 0,
            },
        ]);

        var response = Parse(await CreateDispatcher().HandleAsync(Source, Request("user.getFeatures"), CancellationToken.None));

        var feature = response.GetProperty("result")[0];
        Assert.Equal("autostart.guard", feature.GetProperty("id").GetString());
        Assert.Equal("Enforce", feature.GetProperty("configuredMode").GetString());
        Assert.Equal("Audit", feature.GetProperty("effectiveMode").GetString());
    }

    [Fact]
    public async Task HandleAsync_RunAdminCommand_PassesRequestToBackendAndReturnsResult()
    {
        _backend.RunAdminCommandAsync(Arg.Any<AdminCommandRequest>(), Arg.Any<CancellationToken>())
            .Returns(new AdminCommandResult { Outcome = AdminCommandOutcome.Cancelled, ExitCode = -1 });
        const string paramsJson = "{\"command\":\"SetFeatureMode\",\"feature\":\"autostart.guard\",\"mode\":\"Enforce\",\"checkId\":null}";

        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("shell.runAdminCommand", paramsJson), CancellationToken.None));

        var result = response.GetProperty("result");
        Assert.Equal("Cancelled", result.GetProperty("outcome").GetString());
        Assert.Equal(-1, result.GetProperty("exitCode").GetInt32());
        await _backend.Received(1).RunAdminCommandAsync(
            new AdminCommandRequest { Command = AdminCommand.SetFeatureMode, Feature = "autostart.guard", Mode = FeatureMode.Enforce },
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RunAdminCommandConflict_ReturnsConflictError()
    {
        _backend.RunAdminCommandAsync(Arg.Any<AdminCommandRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new BulwarkRpcException(RpcErrorCodes.Conflict, "另一个管理员操作正在进行，请等待它完成。"));

        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("shell.runAdminCommand", "{\"command\":\"Panic\"}"), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.Conflict, ErrorCode(response));
    }

    [Fact]
    public void CreateServerNotificationEvent_ProducesServerNotificationEventWithTopicAndSeverity()
    {
        var dispatcher = CreateDispatcher();

        var withSeverity = Parse(dispatcher.CreateServerNotificationEvent(
            new ServerNotification { Topic = NotificationTopic.EventsAppended, MaxSeverity = EventSeverityLevel.Warning }));
        var withoutSeverity = Parse(dispatcher.CreateServerNotificationEvent(
            new ServerNotification { Topic = NotificationTopic.SafetyChanged }));

        Assert.Equal("event", withSeverity.GetProperty("type").GetString());
        Assert.Equal("server.notification", withSeverity.GetProperty("name").GetString());
        Assert.Equal("EventsAppended", withSeverity.GetProperty("payload").GetProperty("topic").GetString());
        Assert.Equal("Warning", withSeverity.GetProperty("payload").GetProperty("maxSeverity").GetString());
        Assert.Equal("SafetyChanged", withoutSeverity.GetProperty("payload").GetProperty("topic").GetString());
        Assert.Equal(JsonValueKind.Null, withoutSeverity.GetProperty("payload").GetProperty("maxSeverity").ValueKind);
        Assert.Equal(2, withSeverity.GetProperty("payload").EnumerateObject().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"notificationsEnabled\":true,\"extra\":1}")]
    [InlineData("{\"notificationsEnabled\":\"yes\"}")]
    [InlineData("{\"notificationsEnabled\":null}")]
    public async Task HandleAsync_SetPreferencesWithInvalidParams_ReturnsInvalidArgumentWithoutCallingBackend(string? paramsJson)
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("shell.setPreferences", paramsJson), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ErrorCode(response));
        await _backend.DidNotReceive().SetPreferencesAsync(Arg.Any<DesktopPreferences>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_GetPreferencesWithParams_ReturnsInvalidArgument()
    {
        var response = Parse(await CreateDispatcher().HandleAsync(Source, RequestWithParams("shell.getPreferences", "{\"notificationsEnabled\":true}"), CancellationToken.None));

        Assert.Equal(RpcErrorCodes.InvalidArgument, ErrorCode(response));
        await _backend.DidNotReceive().GetPreferencesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_SetPreferencesThenGetPreferences_ReadsBackWrittenValueWithoutService()
    {
        using var temp = TempDirectory.Create();
        using var store = new DesktopPreferencesStore(Path.Combine(temp.Path, "desktop.json"), new ListLogger<DesktopPreferencesStore>());
        _backend.UserApi.Returns((IUserApi?)null);
        _backend.GetPreferencesAsync(Arg.Any<CancellationToken>()).Returns(call => store.GetAsync(call.Arg<CancellationToken>()));
        _backend.SetPreferencesAsync(Arg.Any<DesktopPreferences>(), Arg.Any<CancellationToken>()).Returns(async call =>
        {
            await store.SetAsync(call.Arg<DesktopPreferences>(), call.Arg<CancellationToken>());
            return await store.GetAsync(call.Arg<CancellationToken>());
        });
        var dispatcher = CreateDispatcher();

        var before = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("shell.getPreferences", null), CancellationToken.None));
        var set = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("shell.setPreferences", "{\"notificationsEnabled\":false}"), CancellationToken.None));
        var after = Parse(await dispatcher.HandleAsync(Source, RequestWithParams("shell.getPreferences", "{}"), CancellationToken.None));

        Assert.True(before.GetProperty("result").GetProperty("notificationsEnabled").GetBoolean());
        Assert.False(set.GetProperty("result").GetProperty("notificationsEnabled").GetBoolean());
        Assert.False(after.GetProperty("result").GetProperty("notificationsEnabled").GetBoolean());
        Assert.Single(after.GetProperty("result").EnumerateObject());
    }

    [Fact]
    public void CreateNavigateEvent_InAppRoute_ProducesShellNavigateEvent()
    {
        var message = Parse(CreateDispatcher().CreateNavigateEvent("/events"));

        Assert.Equal("event", message.GetProperty("type").GetString());
        Assert.Equal("shell.navigate", message.GetProperty("name").GetString());
        Assert.Equal("/events", message.GetProperty("payload").GetProperty("path").GetString());
    }

    [Theory]
    [InlineData("events")]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("")]
    public void CreateNavigateEvent_NotAnInAppRoute_Throws(string path)
    {
        Assert.ThrowsAny<ArgumentException>(() => CreateDispatcher().CreateNavigateEvent(path));
    }

    // 用 ASCII 填充把请求补到恰好 targetBytes 个 UTF-8 字节
    private static string PadToBytes(int targetBytes)
    {
        const string prefix = "{\"type\":\"request\",\"id\":\"1\",\"method\":\"shell.getInfo\",\"pad\":\"";
        const string suffix = "\"}";
        var padding = targetBytes - prefix.Length - suffix.Length;
        return prefix + new string('a', padding) + suffix;
    }
}
