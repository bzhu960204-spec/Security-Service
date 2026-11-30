using Bulwark.Platform.Windows.Safety;

using Microsoft.Extensions.DependencyInjection;

namespace Bulwark.Service.Tests.Ipc;

/// <summary>不读取真实环境变量（开发电脑上可能设置了 BULWARK_SAFETY_CEILING）。</summary>
internal sealed class FixedEnvironmentReader(IReadOnlyDictionary<string, string> values) : IEnvironmentReader
{
    public string? GetVariable(string name) => values.TryGetValue(name, out var value) ? value : null;

    public static Action<IServiceCollection> Use(params (string Name, string Value)[] values) =>
        services => services.AddSingleton<IEnvironmentReader>(new FixedEnvironmentReader(values.ToDictionary(v => v.Name, v => v.Value)));
}
