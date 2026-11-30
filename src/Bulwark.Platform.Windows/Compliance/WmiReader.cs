using System.Management;

using EnumerationOptions = System.Management.EnumerationOptions;

namespace Bulwark.Platform.Windows.Compliance;

/// <summary>只读 WMI 查询（ADR-0010 §2）。只执行 WQL 查询和关联查询，不修改实例、不调用 WMI 方法。</summary>
internal static class WmiReader
{
    public static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(15);

    /// <summary>执行查询，把每个实例的全部属性复制为字典（属性名不区分大小写）。</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object?>> Query(string scopePath, string wql, CancellationToken cancellationToken) =>
        Query(scopePath, wql, QueryTimeout, cancellationToken);

    /// <summary>同上，指定查询超时。</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object?>> Query(string scopePath, string wql, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var searcher = CreateSearcher(scopePath, wql, timeout);
        using var results = searcher.Get();
        var list = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var item in results)
        {
            using (item)
            {
                cancellationToken.ThrowIfCancellationRequested();
                list.Add(ToDictionary(item));
            }
        }

        return list;
    }

    /// <summary>对查询得到的第一个实例做关联查询（ASSOCIATORS OF）；没有实例时返回 null。</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, object?>>? QueryRelated(
        string scopePath,
        string wql,
        string relationshipClass,
        string relatedRole,
        string thisRole,
        CancellationToken cancellationToken)
    {
        using var searcher = CreateSearcher(scopePath, wql, QueryTimeout);
        using var results = searcher.Get();
        foreach (var item in results)
        {
            using (item)
            {
                if (item is not ManagementObject source)
                {
                    continue;
                }

                using var related = source.GetRelated(
                    relatedClass: null,
                    relationshipClass: relationshipClass,
                    relationshipQualifier: null,
                    relatedQualifier: null,
                    relatedRole: relatedRole,
                    thisRole: thisRole,
                    classDefinitionsOnly: false,
                    options: CreateOptions(QueryTimeout));
                var list = new List<IReadOnlyDictionary<string, object?>>();
                foreach (var member in related)
                {
                    using (member)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        list.Add(ToDictionary(member));
                    }
                }

                return list;
            }
        }

        return null;
    }

    public static bool IsMissing(ManagementException exception) =>
        exception.ErrorCode is ManagementStatus.InvalidNamespace or ManagementStatus.InvalidClass;

    public static bool IsAccessDenied(ManagementException exception) =>
        exception.ErrorCode == ManagementStatus.AccessDenied;

    private static ManagementObjectSearcher CreateSearcher(string scopePath, string wql, TimeSpan timeout) =>
        new(new ManagementScope(scopePath), new ObjectQuery(wql), CreateOptions(timeout));

    private static EnumerationOptions CreateOptions(TimeSpan timeout) => new()
    {
        Timeout = timeout,
        ReturnImmediately = true,
        Rewindable = false,
    };

    private static Dictionary<string, object?> ToDictionary(ManagementBaseObject item)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in item.Properties)
        {
            values[property.Name] = property.Value;
        }

        return values;
    }
}
