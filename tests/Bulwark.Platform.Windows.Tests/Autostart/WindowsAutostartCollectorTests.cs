using Bulwark.Core.Autostart;
using Bulwark.Platform.Windows.Autostart;
using Bulwark.Platform.Windows.Signing;
using Bulwark.Testing;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

namespace Bulwark.Platform.Windows.Tests.Autostart;

public sealed class WindowsAutostartCollectorTests
{
    private static readonly SignatureInfo Signed = new(SignatureStatus.Signed, "Contoso", false);

    private readonly IFileSignatureInspector _signatures = Substitute.For<IFileSignatureInspector>();

    public WindowsAutostartCollectorTests()
    {
        _signatures.Inspect(Arg.Any<string>()).Returns(Signed);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WindowsAutostartCollector Create(TimeProvider time, params IAutostartLocationCollector[] collectors) =>
        new(collectors, _signatures, time, NullLogger<WindowsAutostartCollector>.Instance);

    [Fact]
    public async Task CollectAsync_OneCollectorThrows_OthersStillReturnedAndFailureIsChineseError()
    {
        var collector = Create(
            TimeProvider.System,
            new StubCollector(AutostartKind.RegistryRun, result => Add(result, Entry(@"C:\a.exe"))),
            new StubCollector(AutostartKind.Service, _ => throw new InvalidOperationException("secret detail")));

        var snapshot = await collector.CollectAsync(Ct);

        var entry = Assert.Single(snapshot.Entries);
        Assert.Equal(Signed, entry.Signature);
        var error = Assert.Single(snapshot.Errors);
        Assert.Equal(new AutostartSourceError(AutostartKind.Service, AutostartScope.Machine, null, "读取失败：Service"), error);
    }

    [Fact]
    public async Task CollectAsync_CollectorHangs_RecordedAsTimeoutAfterThirtySeconds()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero));
        var hang = new TaskCompletionSource();
        var collector = Create(time, new StubCollector(AutostartKind.ScheduledTask, _ => hang.Task));

        var collecting = collector.CollectAsync(Ct);
        time.Advance(WindowsAutostartCollector.CollectorTimeout - TimeSpan.FromSeconds(1));
        Assert.False(collecting.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));
        var snapshot = await collecting;
        hang.SetResult();

        Assert.Empty(snapshot.Entries);
        Assert.Equal(
            new AutostartSourceError(AutostartKind.ScheduledTask, AutostartScope.Machine, null, WindowsAutostartCollector.TimeoutReason),
            Assert.Single(snapshot.Errors));
    }

    [Fact]
    public async Task CollectAsync_EntryWithoutImagePath_NoSignatureCheck()
    {
        var collector = Create(
            TimeProvider.System,
            new StubCollector(AutostartKind.RegistryRun, result => Add(result, Entry(null))));

        var snapshot = await collector.CollectAsync(Ct);

        Assert.Null(Assert.Single(snapshot.Entries).Signature);
        _signatures.DidNotReceive().Inspect(Arg.Any<string>());
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Integration)]
    public async Task CollectAsync_ThisMachine_CollectsServicesWithoutThrowing()
    {
        var collector = new WindowsAutostartCollector(new FileSignatureInspector(), TimeProvider.System, NullLogger<WindowsAutostartCollector>.Instance);

        var snapshot = await collector.CollectAsync(Ct);

        Assert.Contains(snapshot.Entries, e => e.Kind == AutostartKind.Service);
        Assert.All(snapshot.Entries, e => Assert.Equal(e.Key, e.Key.ToLowerInvariant()));
        Assert.Equal(snapshot.Entries.Count, snapshot.Entries.Select(e => e.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(snapshot.Errors, e => Assert.Contains(e.Reason, c => c is >= '\u4e00' and <= '\u9fff'));
    }

    private static AutostartEntry Entry(string? imagePath) =>
        AutostartSourceResult.Entry(
            AutostartKind.RegistryRun,
            AutostartScope.Machine,
            null,
            @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            imagePath ?? "none",
            imagePath ?? "none",
            new ResolvedImage(imagePath, false),
            enabled: true);

    private static Task Add(AutostartSourceResult result, AutostartEntry entry)
    {
        result.Entries.Add(entry);
        return Task.CompletedTask;
    }

    private sealed class StubCollector(AutostartKind kind, Func<AutostartSourceResult, Task> collect) : IAutostartLocationCollector
    {
        public string Name => kind.ToString();

        public IReadOnlyList<(AutostartKind Kind, AutostartScope Scope)> Locations { get; } = [(kind, AutostartScope.Machine)];

        public string FailureReason => $"读取失败：{kind}";

        public Task CollectAsync(AutostartCollectionContext context, AutostartSourceResult result, CancellationToken cancellationToken) =>
            collect(result);
    }
}
