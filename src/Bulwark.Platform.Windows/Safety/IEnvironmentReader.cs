namespace Bulwark.Platform.Windows.Safety;

/// <summary>读取环境变量的抽象，便于测试。</summary>
public interface IEnvironmentReader
{
    string? GetVariable(string name);
}
