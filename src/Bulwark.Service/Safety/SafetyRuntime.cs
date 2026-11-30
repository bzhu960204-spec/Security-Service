using Bulwark.Core.Safety;

namespace Bulwark.Service.Safety;

/// <summary>
/// 安全相关单例的持有者：由 <see cref="SafetyInitializer"/> 在启动时填充，之前访问一律抛出异常。
/// IPC 等组件注册在 SafetyInitializer 之后，开始接受连接时初始化已经完成。
/// </summary>
internal sealed class SafetyRuntime
{
    private readonly Lock _sync = new();
    private Components? _components;

    public ISafetyState State => Get().State;

    public IFeatureModeProvider Modes => Get().Modes;

    public IMutationGate Gate => Get().Gate;

    public PanicCoordinator Panic => Get().Panic;

    public void Initialize(ISafetyState state, IFeatureModeProvider modes, IMutationGate gate, PanicCoordinator panic)
    {
        lock (_sync)
        {
            if (_components is not null)
            {
                throw new InvalidOperationException("Safety runtime is already initialized.");
            }

            _components = new Components(state, modes, gate, panic);
        }
    }

    private Components Get()
    {
        lock (_sync)
        {
            return _components ?? throw new InvalidOperationException("Safety runtime is not initialized yet.");
        }
    }

    private sealed record Components(ISafetyState State, IFeatureModeProvider Modes, IMutationGate Gate, PanicCoordinator Panic);
}
