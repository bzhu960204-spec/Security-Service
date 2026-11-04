namespace Bulwark.Desktop.Bridge;

/// <summary>
/// DesktopVersion 取自 Desktop 自身程序集的 AssemblyInformationalVersion（去掉 "+commit"），
/// 因为 Desktop 不能引用 Core 中的 ProductInfo。
/// </summary>
public sealed record ShellInfo(string DesktopVersion, string Environment, bool Connected);
