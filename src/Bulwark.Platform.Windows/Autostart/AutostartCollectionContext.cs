using Bulwark.Core.Autostart;

namespace Bulwark.Platform.Windows.Autostart;

/// <summary>一次采集中所有位置采集器共享的只读信息。</summary>
internal sealed class AutostartCollectionContext
{
    public required IReadOnlyList<AutostartUser> Users { get; init; }

    public required string SystemRoot { get; init; }

    public required IReadOnlyDictionary<string, string> SystemEnvironment { get; init; }

    public required Func<string, bool> FileExists { get; init; }

    public UserEnvironmentExpander MachineExpander => new(null, SystemEnvironment);

    public UserEnvironmentExpander ExpanderFor(AutostartUser user) => new(user.ProfilePath, SystemEnvironment);

    /// <summary>输入应已展开环境变量。</summary>
    public ResolvedImage Resolve(string expandedCommandLine) =>
        CommandLineImage.Resolve(expandedCommandLine, FileExists, SystemRoot);
}
