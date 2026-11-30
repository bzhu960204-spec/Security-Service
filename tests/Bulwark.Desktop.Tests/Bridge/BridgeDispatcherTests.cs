using System.Text;
using System.Text.Json;

using Bulwark.Contracts;
using Bulwark.Desktop.Bridge;
using Bulwark.Ipc;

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
    [InlineData("user.unknown")]
    [InlineData("user.whoAmI")]
    [InlineData("user.getServerInfo ")]
    [InlineData("USER.GETSERVERINFO")]
    [InlineData("shell.runAdminCommand")]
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

    // 用 ASCII 填充把请求补到恰好 targetBytes 个 UTF-8 字节
    private static string PadToBytes(int targetBytes)
    {
        const string prefix = "{\"type\":\"request\",\"id\":\"1\",\"method\":\"shell.getInfo\",\"pad\":\"";
        const string suffix = "\"}";
        var padding = targetBytes - prefix.Length - suffix.Length;
        return prefix + new string('a', padding) + suffix;
    }
}
