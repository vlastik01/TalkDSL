using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Analyzers;
using St2Native.Core.Emitters;
using St2Native.Core.Primitives;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class ArchitectureComplianceTests
{
    private static readonly Regex UsingLine = new(@"^\s*(?:global\s+)?using\s+(?:static\s+)?(?:\w+\s*=\s*)?([\w.]+)\s*;", RegexOptions.Multiline);

    [Fact]
    public void Emitters_do_not_use_Roslyn_or_Tonel()
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(CoreDir("Emitters"), "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var token in new[] { "Microsoft.CodeAnalysis", "PharoImporter", "Tonel" })
            {
                if (text.Contains(token, StringComparison.Ordinal))
                    offenders.Add($"{Path.GetFileName(file)}: {token}");
            }
        }

        Assert.True(offenders.Count == 0, "Emitters must not depend on Roslyn or the Tonel importer:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void AppIr_and_primitive_lowering_have_closed_dependencies()
    {
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(CoreDir("AppIr"), "*.cs"))
            violations.AddRange(DisallowedUsings(file, ns => ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal)));

        violations.AddRange(DisallowedUsings(
            Path.Combine(CoreDir("Emitters"), "AppIrPrimitiveLoweringEmitter.cs"),
            ns => ns == "System"
                || ns.StartsWith("System.", StringComparison.Ordinal)
                || ns == "St2Native.Core.AppIr"
                || ns == "St2Native.Core.Primitives"));

        Assert.True(violations.Count == 0, "Disallowed dependencies:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void Catalog_contracts_registered_in_all_targets()
    {
        var targets = new Dictionary<string, string>
        {
            ["C#"] = Lower(AppIrPrimitiveLoweringEmitter.EmitCSharp),
            ["Swift"] = Lower(AppIrPrimitiveLoweringEmitter.EmitSwift),
            ["Kotlin"] = Lower(AppIrPrimitiveLoweringEmitter.EmitKotlin),
        };

        var missing = (
            from contract in CanonicalPrimitiveCatalog.BuiltIn.All
            from target in targets
            where !target.Value.Contains($"\"{contract.QualifiedName}\"", StringComparison.Ordinal)
            select $"{target.Key}: {contract.QualifiedName}").ToList();

        Assert.NotEmpty(CanonicalPrimitiveCatalog.BuiltIn.All);
        Assert.True(missing.Count == 0, "Primitives missing from emitted registries:\n" + string.Join("\n", missing));
    }

    [Theory]
    [InlineData(NativeEmissionMode.Existing)]
    [InlineData(NativeEmissionMode.PureNative)]
    [InlineData(NativeEmissionMode.Release)]
    [InlineData(NativeEmissionMode.Standalone)]
    public void Emit_is_deterministic(NativeEmissionMode mode)
    {
        using var dir = new CounterFixture();
        var first = EmitAll(dir.Path, mode);
        var second = EmitAll(dir.Path, mode);

        foreach (var target in first.Keys)
            Assert.True(first[target] == second[target], $"{mode} {target} output differs between two fresh workspaces");
    }

    [Fact]
    public async Task Native_aot_csharp_is_closed_world()
    {
        using var dir = new CounterFixture();
        var ws = OpenWorkspace(dir.Path, NativeEmissionMode.Release);

        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(ws.EmitCSharp());

        Assert.True(result.CompilerErrors.IsEmpty, "Release C# must compile:\n" + string.Join("\n", result.CompilerErrors));
        Assert.DoesNotContain(result.AnalyzerDiagnostics, d => d.Id == "TDSL001");
    }

    private static string Lower(Action<StringBuilder, CanonicalPrimitiveCatalog?> emit)
    {
        var sb = new StringBuilder();
        emit(sb, CanonicalPrimitiveCatalog.BuiltIn);
        return sb.ToString();
    }

    private static IEnumerable<string> DisallowedUsings(string file, Func<string, bool> allowed) =>
        UsingLine.Matches(File.ReadAllText(file))
            .Select(m => m.Groups[1].Value)
            .Where(ns => !allowed(ns))
            .Select(ns => $"{Path.GetFileName(file)}: using {ns}");

    private static Dictionary<string, string> EmitAll(string root, NativeEmissionMode mode)
    {
        var ws = OpenWorkspace(root, mode);
        return new Dictionary<string, string>
        {
            ["Swift"] = Normalize(ws.EmitSwift()),
            ["Kotlin"] = Normalize(ws.EmitKotlin()),
            ["CSharp"] = Normalize(ws.EmitCSharp()),
        };
    }

    private static SmalltalkWorkspace OpenWorkspace(string root, NativeEmissionMode mode)
    {
        var ws = new SmalltalkWorkspace(root) { EmissionMode = mode };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        Assert.NotNull(ws.ActiveProject);
        return ws;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");

    private static string CoreDir(string folder) => Path.Combine(RepoRoot(), "src", "St2Native.Core", folder);

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TalkDSL.sln")))
                return dir.FullName;
        }

        throw new InvalidOperationException("TalkDSL.sln not found above " + AppContext.BaseDirectory);
    }

    internal static void WriteCounterFixture(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "Shared"));
        Directory.CreateDirectory(Path.Combine(root, "Projects"));
        File.WriteAllText(Path.Combine(root, "Projects", "Projects.st"), """
TalkDSLProject subclass: #CounterMobileProject
    instanceVariableNames: ''
    classVariableNames: ''.

CounterMobileProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'CounterMobileApp'.
        #entryClass -> #CounterApp.
        #packages -> #( 'App' ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
""");
        File.WriteAllText(Path.Combine(root, "Shared", "App.st"), """
SmalltalkMVUApp subclass: #CounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

CounterApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #count -> 0. #step -> 1 }
]

CounterApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | count step |
    count := model at: #count.
    step := model at: #step.
    (msg == #increment) ifTrue: [ ^ model at: #count putImmutable: (count + step) ].
    ^ model
]

CounterApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        add: (Label new text: (model at: #count) asString; yourself);
        yourself
]
""");
    }

    private sealed class CounterFixture : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "talkdsl-arch-" + Guid.NewGuid().ToString("N"));

        public CounterFixture() => WriteCounterFixture(Path);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch
            {
                // Best-effort cleanup for temp emit fixtures.
            }
        }
    }
}
