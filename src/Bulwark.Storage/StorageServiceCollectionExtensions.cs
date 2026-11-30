using Bulwark.Core.Activity;
using Bulwark.Core.Events;
using Bulwark.Core.Retention;
using Bulwark.Core.Safety;
using Bulwark.Core.Settings;
using Bulwark.Storage.Migrations;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Storage;

public static class StorageServiceCollectionExtensions
{
    /// <summary>注册存储层。调用方还需要提供 <see cref="Core.Hosting.IAppPaths"/> 和 <see cref="TimeProvider"/>。</summary>
    public static IServiceCollection AddBulwarkStorage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<IMigrationSource, EmbeddedMigrationSource>();
        services.AddSingleton<MigrationRunner>();
        services.AddSingleton<IEventStore, SqliteEventStore>();
        services.AddSingleton<ISettingsStore, SqliteSettingsStore>();
        services.AddSingleton<IMutationStore, SqliteMutationStore>();
        services.AddSingleton<IActivityStore, SqliteActivityStore>();
        services.AddSingleton<IRetentionTask, ActivityRetentionTask>();
        return services;
    }
}
