using System.Text.Json;
using System.Text.Json.Serialization;

namespace St2Native.Core.Emitters;

public class InteropLibrary
{
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("kind")] public string Kind { get; set; } = string.Empty;
    [JsonPropertyName("packageOrPath")] public string PackageOrPath { get; set; } = string.Empty;
    [JsonPropertyName("nugetPackage")] public string? NugetPackage { get; set; }
    [JsonPropertyName("nugetVersion")] public string? NugetVersion { get; set; }
    [JsonPropertyName("imports")] public List<string> Imports { get; set; } = new();
}

public class SelectorMappingRule
{
    [JsonPropertyName("receiverType")] public string ReceiverType { get; set; } = string.Empty;
    [JsonPropertyName("selector")] public string Selector { get; set; } = string.Empty;
    [JsonPropertyName("qualifiedName")] public string? QualifiedName { get; set; }
    [JsonPropertyName("isPure")] public bool? IsPure { get; set; }
    [JsonPropertyName("executionMode")] public string? ExecutionMode { get; set; }
    [JsonPropertyName("inputTypes")] public List<string>? InputTypes { get; set; }
    [JsonPropertyName("outputType")] public string? OutputType { get; set; }
    [JsonPropertyName("errorKinds")] public List<string>? ErrorKinds { get; set; }
    [JsonPropertyName("swiftTemplate")] public string? SwiftTemplate { get; set; }
    [JsonPropertyName("kotlinTemplate")] public string? KotlinTemplate { get; set; }
    [JsonPropertyName("csharpTemplate")] public string? CSharpTemplate { get; set; }
    [JsonPropertyName("csharpDesktopTemplate")] public string? CSharpDesktopTemplate { get; set; }
}

public class InteropConfig
{
    [JsonPropertyName("libraries")] public List<InteropLibrary> Libraries { get; set; } = new();
    [JsonPropertyName("mappings")] public List<SelectorMappingRule> Mappings { get; set; } = new();
}

public class SelectorMapper
{
    public InteropConfig Config { get; }

    public SelectorMapper(InteropConfig config)
    {
        Config = config;
    }

    public static SelectorMapper LoadFromDirectory(string projectRoot)
    {
        var path = Path.Combine(projectRoot, "talkdsl.interop.json");
        if (!File.Exists(path))
            return new SelectorMapper(new InteropConfig());

        var json = File.ReadAllText(path);
        var cfg = JsonSerializer.Deserialize<InteropConfig>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? new InteropConfig();
        return new SelectorMapper(cfg);
    }

    public SelectorMappingRule? FindRule(string receiverType, string selector)
        => Config.Mappings.FirstOrDefault(m =>
            string.Equals(m.ReceiverType, receiverType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(m.Selector, selector, StringComparison.Ordinal));
}
