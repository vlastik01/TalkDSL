using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using St2Native.Core.AppIr;
using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Parsing;
using St2Native.Core.Primitives;
using Xunit;

namespace St2Native.Core.Tests;

public class AppIrPrimitiveContractTests
{
    [Theory]
    [InlineData("Task<String>")]
    [InlineData("Task<string>")]
    [InlineData("HttpResponseMessage")]
    [InlineData("ReadOnlySpan<char>")]
    [InlineData("Exception")]
    [InlineData("System.Exception")]
    [InlineData("Throwable")]
    [InlineData("URLSession")]
    [InlineData("OkHttpClient")]
    [InlineData("dynamic")]
    [InlineData("object")]
    public void Canonical_parser_rejects_platform_specific_types(string rawType)
    {
        Assert.True(AppIrTypeNormalizer.IsForbiddenPlatformType(rawType));
        Assert.False(AppIrTypeNormalizer.TryParseCanonical(rawType, out _, out var err));
        Assert.NotNull(err);
    }

    [Fact]
    public void Type_normalizer_rewrites_legacy_csharp_types_to_canonical_ir_types()
    {
        var (taskStr, taskRewritten, _) = AppIrTypeNormalizer.AuditAndNormalize("Task<string>");
        Assert.True(taskRewritten);
        Assert.Equal(AppIrTypes.String, taskStr);

        var (resp, respRewritten, _) = AppIrTypeNormalizer.AuditAndNormalize("HttpResponseMessage");
        Assert.True(respRewritten);
        Assert.Equal(AppIrTypes.String, resp);

        var (span, spanRewritten, _) = AppIrTypeNormalizer.AuditAndNormalize("ReadOnlySpan<char>");
        Assert.True(spanRewritten);
        Assert.Equal(AppIrTypes.String, span);

        var (bytes, bytesRewritten, _) = AppIrTypeNormalizer.AuditAndNormalize("byte[]");
        Assert.True(bytesRewritten);
        Assert.Equal(AppIrTypes.Bytes, bytes);

        var (optStr, optRewritten, _) = AppIrTypeNormalizer.AuditAndNormalize("string?");
        Assert.True(optRewritten);
        Assert.Equal(AppIrTypes.Optional(AppIrTypes.String), optStr);
    }

    [Fact]
    public void BuiltIn_primitive_catalog_declares_complete_canonical_contracts_with_zero_platform_leaks()
    {
        var catalog = CanonicalPrimitiveCatalog.BuiltIn;
        Assert.NotEmpty(catalog.All);

        var diagnostics = PrimitiveContractValidator.ValidateContracts(catalog);
        Assert.Empty(diagnostics);

        Assert.Contains(catalog.All, c => c.ExecutionMode == AppIrExecutionMode.Sync);
        Assert.Contains(catalog.All, c => c.ExecutionMode == AppIrExecutionMode.Async);
        Assert.Contains(catalog.All, c => c.ExecutionMode == AppIrExecutionMode.EventStream);

        foreach (var contract in catalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(contract.QualifiedName));
            Assert.Equal(contract.Selector.Count(ch => ch == ':'), contract.Arity);
            Assert.NotEmpty(contract.ErrorKinds);
            Assert.NotEmpty(contract.OutputSchema.ErrorKinds);

            foreach (var param in contract.InputSchema.Parameters)
            {
                foreach (var t in AppIrTypes.Walk(param.Type))
                    Assert.False(AppIrTypeNormalizer.IsForbiddenPlatformType(t.CanonicalName));
            }
            foreach (var t in AppIrTypes.Walk(contract.OutputSchema))
                Assert.False(AppIrTypeNormalizer.IsForbiddenPlatformType(t.CanonicalName));
        }
    }

    [Fact]
    public void Interop_config_with_platform_type_is_rejected_during_catalog_load()
    {
        var cfg = new InteropConfig
        {
            Mappings = new List<SelectorMappingRule>
            {
                new()
                {
                    ReceiverType = "LeakyClient",
                    Selector = "fetch:",
                    QualifiedName = "io.talkdsl.leaky.Fetch",
                    IsPure = false,
                    ExecutionMode = "Async",
                    InputTypes = new List<string> { "ReadOnlySpan<char>" },
                    OutputType = "HttpResponseMessage",
                    ErrorKinds = new List<string> { "NetworkError" }
                }
            }
        };

        var ex = Assert.Throws<InvalidOperationException>(() => CanonicalPrimitiveCatalog.FromInteropConfig(cfg));
        Assert.Contains("Platform-specific type", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Interop_mapping_without_qualified_name_gets_a_valid_default_name()
    {
        var cfg = new InteropConfig
        {
            Mappings = new List<SelectorMappingRule>
            {
                new() { ReceiverType = "Foo", Selector = "bar:" }
            }
        };

        var catalog = CanonicalPrimitiveCatalog.FromInteropConfig(cfg);

        Assert.True(catalog.TryGetByCall("Foo", "bar:", out var contract));
        Assert.Equal("io.talkdsl.interop.foo.Bar_", contract.QualifiedName);
        Assert.DoesNotContain(PrimitiveContractValidator.ValidateContracts(catalog), d => d.Code == "TDSL_PRIM_CONTRACT");
    }

    [Fact]
    public void Interop_override_with_different_receiver_casing_keeps_the_built_in_receiver()
    {
        var cfg = new InteropConfig
        {
            Mappings = new List<SelectorMappingRule>
            {
                new()
                {
                    ReceiverType = "http",
                    Selector = "get:",
                    QualifiedName = "io.talkdsl.http.Get",
                    ExecutionMode = "Async"
                }
            }
        };

        var catalog = CanonicalPrimitiveCatalog.FromInteropConfig(cfg);

        Assert.True(catalog.TryGetByCall("Http", "get:", out var contract));
        Assert.Equal("Http", contract.ReceiverType);
        Assert.False(catalog.TryGetByCall("http", "get:", out _));
    }

    [Fact]
    public void Validator_flags_arity_type_mismatch_and_impure_render_calls_including_transitive_helpers()
    {
        var src = """
SmalltalkMVUApp subclass: #BadProbeApp
    instanceVariableNames: ''
    classVariableNames: ''.

BadProbeApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | a b c |
    a := PricingEngine calculateTotalFor: 'not-a-number' taxRate: 0.08.
    b := Http get: 'https://example.com' extra: 'bad'.
    c := Os env: nil.
    ^ model
]

BadProbeApp >> helperFetch [
    <protocol: 'helpers'>
    ^ Http get: 'https://example.com'
]

BadProbeApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | direct transitive |
    direct := Os env: 'HOME'.
    transitive := self helperFetch.
    ^ Label new text: 'hi'; yourself
]
""";
        var parser = new SmalltalkParser();
        var (classes, methods) = parser.ParseSource(src, "BadProbeApp.st", TargetPlatform.Shared, "App");
        var diags = PrimitiveContractValidator.ValidateMethods(methods, CanonicalPrimitiveCatalog.BuiltIn);

        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_TYPE" && d.PrimitiveQualifiedName == "io.talkdsl.pricing.CalculateTax");
        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_ARITY" && d.PrimitiveQualifiedName == "io.talkdsl.http.Get");
        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_TYPE" && d.PrimitiveQualifiedName == "io.talkdsl.os.Env");
        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_PURITY" && d.PrimitiveQualifiedName == "io.talkdsl.os.Env");
        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_PURITY" && d.PrimitiveQualifiedName == "io.talkdsl.http.Get" && d.Message.Contains("transitively", StringComparison.Ordinal));

        var mapper = new SelectorMapper(new InteropConfig());
        Assert.Throws<PrimitiveValidationException>(() => new CSharpEmitter(mapper).Emit(classes, methods));
        Assert.Throws<PrimitiveValidationException>(() => new SwiftEmitter(mapper).Emit(classes, methods));
        Assert.Throws<PrimitiveValidationException>(() => new KotlinEmitter(mapper).Emit(classes, methods));
    }

    [Fact]
    public async Task Validator_accepts_valid_pure_render_and_typed_update_primitive_calls()
    {
        var src = """
SmalltalkMVUApp subclass: #GoodProbeApp
    instanceVariableNames: ''
    classVariableNames: ''.

GoodProbeApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #total -> 0. #body -> '' }
]

GoodProbeApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | total |
    total := PricingEngine calculateTotalFor: 100 taxRate: 0.08.
    ^ (model at: #total putImmutable: total)
        withCmd: ((Http get: 'https://example.com') toCmdOnSuccess: [ :txt | #{ #type -> #loaded. #value -> txt } ] onError: [ :e | #failed ])
]

GoodProbeApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | w total |
    w := Screen width.
    total := PricingEngine calculateTotalFor: 50 taxRate: 0.1.
    ^ VerticalStack new
        add: (Label new text: (w asString , ' / ' , total asString); yourself);
        yourself
]
""";
        var parser = new SmalltalkParser();
        var (classes, methods) = parser.ParseSource(src, "GoodProbeApp.st", TargetPlatform.Shared, "App");
        var diags = PrimitiveContractValidator.ValidateMethods(methods, CanonicalPrimitiveCatalog.BuiltIn);
        Assert.Empty(diags);

        var mapper = new SelectorMapper(new InteropConfig());
        var csharp = new CSharpEmitter(mapper).Emit(classes, methods);
        var swift = new SwiftEmitter(mapper).Emit(classes, methods);
        var kotlin = new KotlinEmitter(mapper).Emit(classes, methods);

        // Task 2.4: Native AOT C# must have zero System.Reflection, dynamic, or Activator.CreateInstance.
        Assert.DoesNotContain("System.Reflection", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("Activator.CreateInstance", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("dynamic ", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("GetMethod(", csharp, StringComparison.Ordinal);
        Assert.Contains("public enum AppIrErrorKind", csharp, StringComparison.Ordinal);
        Assert.Contains("public readonly record struct AppIrOptional<T>", csharp, StringComparison.Ordinal);
        Assert.Contains("public readonly record struct AppIrResult<T>", csharp, StringComparison.Ordinal);
        Assert.Contains("public static class TalkDSLPrimitives", csharp, StringComparison.Ordinal);

        // Verify emitted Native AOT C# compiles cleanly with Roslyn (zero errors, zero TDSL001–TDSL004 diagnostics).
        var analysis = await Analyzers.TalkDslAnalyzerRunner.AnalyzeCSharpAsync(csharp);
        Assert.Empty(analysis.CompilerErrors);
        Assert.Empty(analysis.AnalyzerDiagnostics);

        // Task 2.5: Swift emits idiomatic Optional, Result<T, AppIrError>, Sendable closed enums.
        Assert.Contains("public enum AppIrErrorKind: String, Error, Sendable, Equatable, Hashable", swift, StringComparison.Ordinal);
        Assert.Contains("public struct AppIrError: Error, Sendable, Equatable", swift, StringComparison.Ordinal);
        Assert.Contains("-> Result<Double, AppIrError>", swift, StringComparison.Ordinal);
        Assert.Contains("-> Result<String?, AppIrError>", swift, StringComparison.Ordinal);
        Assert.Contains("public enum TalkDSLPrimitives", swift, StringComparison.Ordinal);

        // Task 2.5: Kotlin emits idiomatic nullable T?, sealed class AppIrResult<out T>, closed enum AppIrErrorKind.
        Assert.Contains("enum class AppIrErrorKind", kotlin, StringComparison.Ordinal);
        Assert.Contains("sealed class AppIrResult<out T>", kotlin, StringComparison.Ordinal);
        Assert.Contains("data class Ok<out T>(val value: T) : AppIrResult<T>()", kotlin, StringComparison.Ordinal);
        Assert.Contains("data class Err(val error: AppIrError) : AppIrResult<Nothing>()", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun osEnv(name: String): AppIrResult<String?>", kotlin, StringComparison.Ordinal);
        Assert.Contains("object TalkDSLPrimitives", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void Target_type_mappers_lower_all_canonical_ir_types_idiomatically()
    {
        Assert.Equal("bool", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Bool));
        Assert.Equal("long", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Int64));
        Assert.Equal("double", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Float64));
        Assert.Equal("string", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.String));
        Assert.Equal("byte[]", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Bytes));
        Assert.Equal("AppIrOptional<string>", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Optional(AppIrTypes.String)));
        Assert.Equal("IReadOnlyList<long>", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.List(AppIrTypes.Int64)));
        Assert.Equal("IReadOnlyDictionary<string, string>", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Map(AppIrTypes.String)));
        Assert.Equal("AppIrResult<string>", AppIrPrimitiveLoweringEmitter.MapCSharpType(AppIrTypes.Result(AppIrTypes.String, AppIrErrorKind.NetworkError)));

        Assert.Equal("Bool", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Bool));
        Assert.Equal("Int64", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Int64));
        Assert.Equal("Double", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Float64));
        Assert.Equal("String", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.String));
        Assert.Equal("Data", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Bytes));
        Assert.Equal("String?", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Optional(AppIrTypes.String)));
        Assert.Equal("[Int64]", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.List(AppIrTypes.Int64)));
        Assert.Equal("[String: String]", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Map(AppIrTypes.String)));
        Assert.Equal("Result<String, AppIrError>", AppIrPrimitiveLoweringEmitter.MapSwiftType(AppIrTypes.Result(AppIrTypes.String, AppIrErrorKind.NetworkError)));

        Assert.Equal("Boolean", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Bool));
        Assert.Equal("Long", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Int64));
        Assert.Equal("Double", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Float64));
        Assert.Equal("String", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.String));
        Assert.Equal("ByteArray", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Bytes));
        Assert.Equal("String?", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Optional(AppIrTypes.String)));
        Assert.Equal("List<Long>", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.List(AppIrTypes.Int64)));
        Assert.Equal("Map<String, String>", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Map(AppIrTypes.String)));
        Assert.Equal("AppIrResult<String>", AppIrPrimitiveLoweringEmitter.MapKotlinType(AppIrTypes.Result(AppIrTypes.String, AppIrErrorKind.NetworkError)));
    }

    [Fact]
    public void SampleApp_passes_compile_time_primitive_validation_and_emits_aot_csharp_swift_kotlin()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var sampleDir = Path.Combine(repoRoot, "SampleApp");
        if (!Directory.Exists(sampleDir))
            return;

        var ws = new Workspace.SmalltalkWorkspace(sampleDir);
        Assert.Empty(ws.ValidatePrimitives());

        var csharp = ws.EmitCSharp();
        var swift = ws.EmitSwift();
        var kotlin = ws.EmitKotlin();

        Assert.DoesNotContain("System.Reflection", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("Activator.CreateInstance", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("dynamic ", csharp, StringComparison.Ordinal);
        Assert.Contains("public static class TalkDSLPrimitives", csharp, StringComparison.Ordinal);
        Assert.Contains("public enum TalkDSLPrimitives", swift, StringComparison.Ordinal);
        Assert.Contains("object TalkDSLPrimitives", kotlin, StringComparison.Ordinal);
    }
}
