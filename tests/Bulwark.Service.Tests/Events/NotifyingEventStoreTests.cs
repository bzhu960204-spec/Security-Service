using Bulwark.Contracts;
using Bulwark.Core.Events;
using Bulwark.Ipc;
using Bulwark.Service.Events;
using Bulwark.Service.Ipc;
using Bulwark.Service.Tests.Ipc;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Tests.Events;

public sealed class NotifyingEventStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AppendAsync_Success_PublishesEventsAppendedWithMaxSeverity()
    {
        var notifications = new RecordingNotificationPublisher();
        var store = new NotifyingEventStore(new RecordingEventStore(), notifications);

        await store.AppendAsync(
        [
            RecordingEventStore.Event("a", EventSeverity.Info),
            RecordingEventStore.Event("b", EventSeverity.Critical),
            RecordingEventStore.Event("c", EventSeverity.Warning),
        ], Ct);

        var notification = Assert.Single(notifications.Published);
        Assert.Equal(NotificationTopic.EventsAppended, notification.Topic);
        Assert.Equal(EventSeverityLevel.Critical, notification.MaxSeverity);
    }

    [Fact]
    public async Task AppendAsync_InnerFails_DoesNotPublish()
    {
        var notifications = new RecordingNotificationPublisher();
        var store = new NotifyingEventStore(new RecordingEventStore { FailNextAppend = true }, notifications);

        await Assert.ThrowsAsync<IOException>(() => store.AppendAsync([RecordingEventStore.Event("a")], Ct));

        Assert.Empty(notifications.Published);
    }

    [Fact]
    public async Task AppendAsync_EmptyBatch_DoesNotPublish()
    {
        var notifications = new RecordingNotificationPublisher();
        var store = new NotifyingEventStore(new RecordingEventStore(), notifications);

        await store.AppendAsync([], Ct);

        Assert.Empty(notifications.Published);
    }

    [Fact]
    public async Task Host_DirectAuditWrite_TriggersEventsAppendedAndSafetyChanged()
    {
        var notifications = new RecordingNotificationPublisher();
        await using var server = await IpcTestServer.StartAsync(Ct, configureServices: services =>
        {
            FixedEnvironmentReader.Use()(services);
            services.AddSingleton<INotificationPublisher>(notifications);
        });
        Assert.IsType<NotifyingEventStore>(server.Host.Services.GetRequiredService<IEventStore>());
        var target = ActivatorUtilities.CreateInstance<AdminApiTarget>(
            server.Host.Services,
            new AdminCaller(TestCallers.Create(PipeChannel.Admin, elevated: true)));

        await target.PanicAsync(new PanicRequest { Reason = "测试" }, Ct);

        Assert.Contains(notifications.Published, n => n is { Topic: NotificationTopic.EventsAppended, MaxSeverity: EventSeverityLevel.Critical });
        Assert.Contains(notifications.Published, n => n.Topic == NotificationTopic.SafetyChanged);
    }
}
