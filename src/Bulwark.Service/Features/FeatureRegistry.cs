using Bulwark.Core.Features;
using Bulwark.Core.Safety;

namespace Bulwark.Service.Features;

/// <summary>
/// 依赖注入中登记的全部功能描述与运行体（ADR-0009 §1.1）。描述 ID 重复、运行体没有对应描述、
/// 同一功能有多个运行体时构造失败，从而让服务启动失败。
/// </summary>
internal sealed class FeatureRegistry
{
    private readonly Dictionary<FeatureId, FeatureDescriptor> _descriptors;
    private readonly Dictionary<FeatureId, IFeature> _runners;

    public FeatureRegistry(IEnumerable<FeatureDescriptor> descriptors, IEnumerable<IFeature> runners)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        ArgumentNullException.ThrowIfNull(runners);

        _descriptors = [];
        var ordered = new List<FeatureDescriptor>();
        foreach (var descriptor in descriptors)
        {
            if (!_descriptors.TryAdd(descriptor.Id, descriptor))
            {
                throw new InvalidOperationException($"Feature '{descriptor.Id}' is registered more than once.");
            }

            ordered.Add(descriptor);
        }

        _runners = [];
        foreach (var runner in runners)
        {
            if (!_descriptors.ContainsKey(runner.Id))
            {
                throw new InvalidOperationException($"Feature runner {runner.GetType().Name} has no descriptor for '{runner.Id}'.");
            }

            if (!_runners.TryAdd(runner.Id, runner))
            {
                throw new InvalidOperationException($"Feature '{runner.Id}' has more than one runner.");
            }
        }

        Descriptors = ordered;
    }

    /// <summary>按注册顺序。</summary>
    public IReadOnlyList<FeatureDescriptor> Descriptors { get; }

    public bool IsRegistered(FeatureId feature) => _descriptors.ContainsKey(feature);

    public FeatureDescriptor? Find(FeatureId feature) => _descriptors.GetValueOrDefault(feature);

    public IFeature? FindRunner(FeatureId feature) => _runners.GetValueOrDefault(feature);
}
