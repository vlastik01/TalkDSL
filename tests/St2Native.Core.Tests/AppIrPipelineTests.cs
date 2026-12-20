using System.Text.Json;
using St2Native.Core.AppIr;
using St2Native.Core.AppIrBridge;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class AppIrPipelineTests
{
    [Fact]
    public void Maui_to_appir_records_view_models_commands_and_types()
    {
        var maui = Path.Combine(RepoRoot(), "MauiSamples/TaskCounterMaui");
        if (!Directory.Exists(maui)) return;
        var outDir = TempDir();
        try
        {
            var result = MauiToAppIr.Migrate(maui, outDir);
            var doc = result.Document;

            Assert.Equal("mvvm", doc.Pattern);
            Assert.Equal("maui", doc.Origin!.Kind);
            var vm = Assert.Single(doc.App!.ViewModels);
            Assert.Equal("MainViewModel", vm.Name);
            Assert.Equal("MainPage", vm.Page);
            Assert.Contains(vm.Commands, c => c.Name == "IncrementCommand" && c.Action == "increment");
            Assert.Contains("count", vm.Properties);
            Assert.Equal("List<String>", doc.App.State.Single(f => f.Name == "tasks").Type);

            Assert.True(File.Exists(result.DocumentPath));
            Assert.True(File.Exists(Path.Combine(outDir, MauiToAppIr.SchemaFileName)));
            Assert.DoesNotContain(AppIrDocumentValidator.Validate(AppIrJson.Load(result.DocumentPath)), d => d.IsError);
        }
        finally
        {
            Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void Appir_print_emits_the_same_native_code_as_the_original_project()
    {
        var source = Path.Combine(RepoRoot(), "tutorials/Errands");
        var original = TempDir();
        var fromAppIr = TempDir();
        try
        {
            CopyDirectory(source, original);
            new SmalltalkWorkspace(original).RebuildAllTargets();

            var doc = AppIrJson.Deserialize(AppIrJson.Serialize(TalkDslToAppIr.LiftProject(original, out _)));
            AppIrToTalkDsl.CopySupportFiles(original, fromAppIr);
            AppIrToTalkDsl.WriteProject(doc, fromAppIr);
            new SmalltalkWorkspace(fromAppIr).RebuildAllTargets();

            var a = Snapshot(Path.Combine(original, "Generated"));
            var b = Snapshot(Path.Combine(fromAppIr, "Generated"));
            Assert.NotEmpty(a);
            Assert.Equal(a.Keys.Order(), b.Keys.Order());
            foreach (var (path, text) in a)
                Assert.True(text == b[path], $"Generated file differs: {path}");
        }
        finally
        {
            Directory.Delete(original, recursive: true);
            Directory.Delete(fromAppIr, recursive: true);
        }
    }

    [Theory]
    [InlineData("tutorials/Errands")]
    [InlineData("MauiSamples/TaskCounterMaui/TaskCounterMaui-TalkDSL")]
    [InlineData("MauiSamples/SampleMAUI/SampleMAUI-TalkDSL")]
    public void Serialized_documents_conform_to_the_json_schema(string relativeRoot)
    {
        var root = Path.Combine(RepoRoot(), relativeRoot);
        if (!Directory.Exists(root)) return;
        var doc = TalkDslToAppIr.LiftProject(root, out _);
        doc.JsonSchema = "./appir.schema.json";
        doc.App?.ViewModels.Add(new AppIrViewModel { Name = "VM", Commands = { new AppIrCommandBinding { Name = "C", Action = "a" } } });

        using var schema = JsonDocument.Parse(AppIrJsonSchema.Read());
        using var json = JsonDocument.Parse(AppIrJson.Serialize(doc));
        var errors = new List<string>();
        MiniSchema.Check(schema.RootElement, schema.RootElement, json.RootElement, "$", errors);
        Assert.True(errors.Count == 0, string.Join("\n", errors.Take(20)));
    }

    [Fact]
    public void Schema_lists_every_serializer_discriminator()
    {
        using var schema = JsonDocument.Parse(AppIrJsonSchema.Read());
        var defs = schema.RootElement.GetProperty("$defs");
        foreach (var (def, discriminator, baseType) in new[] { ("op", "op", typeof(AppIrOp)), ("expr", "kind", typeof(AppIrExpr)), ("fileItem", "item", typeof(AppIrFileItem)) })
        {
            var inSchema = defs.GetProperty(def).GetProperty("oneOf").EnumerateArray()
                .Select(v => v.GetProperty("properties").GetProperty(discriminator).GetProperty("const").GetString())
                .ToHashSet();
            var inCode = baseType.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonDerivedTypeAttribute), false)
                .Cast<System.Text.Json.Serialization.JsonDerivedTypeAttribute>()
                .Select(a => (string)a.TypeDiscriminator!)
                .ToHashSet();
            Assert.Equal(inCode.Order(), inSchema.Order());
        }
    }

    /// <summary>Subset of JSON Schema used by appir.schema.json: $ref, type, const, enum, properties,
    /// required, additionalProperties: false, items, oneOf.</summary>
    private static class MiniSchema
    {
        public static void Check(JsonElement root, JsonElement schema, JsonElement value, string path, List<string> errors)
        {
            if (schema.TryGetProperty("$ref", out var r))
            {
                var name = r.GetString()!["#/$defs/".Length..];
                Check(root, root.GetProperty("$defs").GetProperty(name), value, path, errors);
                return;
            }
            if (schema.TryGetProperty("const", out var c) && c.GetRawText() != value.GetRawText())
                errors.Add($"{path}: expected {c.GetRawText()}");
            if (schema.TryGetProperty("enum", out var e) && e.EnumerateArray().All(x => x.GetRawText() != value.GetRawText()))
                errors.Add($"{path}: {value.GetRawText()} not in enum");
            if (schema.TryGetProperty("type", out var t))
            {
                var allowed = t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString()!).ToList() : new List<string> { t.GetString()! };
                if (!allowed.Contains(TypeName(value)) && !(allowed.Contains("number") && TypeName(value) == "integer"))
                    errors.Add($"{path}: expected {string.Join("|", allowed)}, got {TypeName(value)}");
            }
            if (schema.TryGetProperty("oneOf", out var oneOf))
            {
                var matches = oneOf.EnumerateArray().Select(variant =>
                {
                    var sub = new List<string>();
                    Check(root, variant, value, path, sub);
                    return sub;
                }).ToList();
                if (matches.Count(m => m.Count == 0) != 1)
                    errors.Add($"{path}: matches {matches.Count(m => m.Count == 0)} oneOf variants; closest: {string.Join("; ", matches.OrderBy(m => m.Count).First().Take(3))}");
            }
            if (value.ValueKind == JsonValueKind.Object)
            {
                var props = schema.TryGetProperty("properties", out var p) ? p : default;
                if (schema.TryGetProperty("required", out var req))
                    foreach (var name in req.EnumerateArray().Select(x => x.GetString()!))
                        if (!value.TryGetProperty(name, out _)) errors.Add($"{path}: missing '{name}'");
                foreach (var prop in value.EnumerateObject())
                {
                    if (props.ValueKind == JsonValueKind.Object && props.TryGetProperty(prop.Name, out var propSchema))
                        Check(root, propSchema, prop.Value, $"{path}.{prop.Name}", errors);
                    else if (schema.TryGetProperty("additionalProperties", out var ap) && ap.ValueKind == JsonValueKind.False)
                        errors.Add($"{path}: unexpected property '{prop.Name}'");
                }
            }
            if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
            {
                int i = 0;
                foreach (var element in value.EnumerateArray())
                    Check(root, items, element, $"{path}[{i++}]", errors);
            }
        }

        private static string TypeName(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.Object => "object",
            JsonValueKind.Array => "array",
            JsonValueKind.String => "string",
            JsonValueKind.Number => "integer",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            _ => "null"
        };
    }

    private static Dictionary<string, string> Snapshot(string dir)
        => Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith('.'))
                .ToDictionary(f => Path.GetRelativePath(dir, f), File.ReadAllText)
            : new Dictionary<string, string>();

    private static void CopyDirectory(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, file);
            if (rel.Replace('\\', '/').Split('/').Any(p => p is "Generated" or "bin" or "obj" || p.StartsWith('.'))) continue;
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "appir-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TalkDSL.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("TalkDSL.sln not found above " + AppContext.BaseDirectory);
    }
}
