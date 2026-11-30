using System.Xml.Linq;

namespace Bulwark.Architecture.Tests;

/// <summary>Sysmon 推荐配置（T1.10、ADR-0012）：只记录事件 1、3，其他事件全部关闭，不启用任何拦截功能。</summary>
public sealed class SysmonConfigTests
{
    private static readonly string ConfigPath = Path.Combine(RepositoryLayout.Root, "assets", "sysmon", "bulwark-sysmon.xml");

    private static readonly string[] RecordedEvents = ["ProcessCreate", "NetworkConnect"];

    // Sysmon schema 4.90 中除 ProcessCreate、NetworkConnect 外可配置的全部事件
    private static readonly string[] DisabledEvents =
    [
        "FileCreateTime", "ProcessTerminate", "DriverLoad", "ImageLoad", "CreateRemoteThread", "RawAccessRead",
        "ProcessAccess", "FileCreate", "RegistryEvent", "FileCreateStreamHash", "PipeEvent", "WmiEvent", "DnsQuery",
        "FileDelete", "ClipboardChange", "ProcessTampering", "FileDeleteDetected", "FileBlockExecutable",
        "FileBlockShredding", "FileExecutableDetected",
    ];

    private static XElement LoadFilters()
    {
        var document = XDocument.Load(ConfigPath);
        var root = document.Root ?? throw new InvalidOperationException("Empty Sysmon configuration.");
        Assert.Equal("Sysmon", root.Name.LocalName);
        Assert.Equal("4.90", (string?)root.Attribute("schemaversion"));
        return root.Element("EventFiltering") ?? throw new InvalidOperationException("No EventFiltering element.");
    }

    private static List<XElement> EventRules(XElement filters) =>
        [.. filters.Elements("RuleGroup").SelectMany(group => group.Elements())];

    [Fact]
    public void SysmonConfig_OnlyProcessCreateAndNetworkConnect_AreRecordedThroughExcludeRules()
    {
        var rules = EventRules(LoadFilters());

        foreach (var name in RecordedEvents)
        {
            var rule = Assert.Single(rules, r => r.Name.LocalName == name);
            Assert.Equal("exclude", (string?)rule.Attribute("onmatch"));
        }
    }

    [Fact]
    public void SysmonConfig_EveryOtherEvent_IsExplicitlyDisabled()
    {
        var rules = EventRules(LoadFilters());

        foreach (var name in DisabledEvents)
        {
            var rule = Assert.Single(rules, r => r.Name.LocalName == name);
            Assert.Equal("include", (string?)rule.Attribute("onmatch"));
            Assert.False(rule.HasElements, $"{name} must be an empty include rule (logs nothing).");
        }

        Assert.All(rules, r => Assert.Contains(r.Name.LocalName, RecordedEvents.Concat(DisabledEvents)));
    }

    [Fact]
    public void SysmonConfig_ProcessExclusions_AreExactSystem32Paths()
    {
        var exclusions = EventRules(LoadFilters())
            .Single(r => r.Name.LocalName == "ProcessCreate")
            .Elements()
            .ToList();

        Assert.NotEmpty(exclusions);
        Assert.All(exclusions, e =>
        {
            Assert.Equal("Image", e.Name.LocalName);
            Assert.Equal("is", (string?)e.Attribute("condition"));
            Assert.StartsWith(@"C:\Windows\System32\", e.Value, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void SysmonConfig_Options_Sha256OnlyAndNoDnsLookup()
    {
        var root = XDocument.Load(ConfigPath).Root ?? throw new InvalidOperationException("Empty Sysmon configuration.");

        Assert.Equal("sha256", root.Element("HashAlgorithms")?.Value, ignoreCase: true);
        Assert.Equal("False", root.Element("DnsLookup")?.Value, ignoreCase: true);
    }
}
