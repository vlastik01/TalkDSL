using Microsoft.CodeAnalysis;

namespace St2Native.Core.Analyzers;

public static class TalkDslDiagnostics
{
    public const string Category = "TalkDSL.Guardrails";

    public const string ClosedWorldId = "TDSL001";
    public const string RenderPurityId = "TDSL002";
    public const string NoExternalMutationId = "TDSL003";
    public const string RenderDeterminismId = "TDSL004";

    public static readonly DiagnosticDescriptor ClosedWorld = new(
        id: ClosedWorldId,
        title: "TalkDSL closed-world violation",
        messageFormat: "TalkDSL closed-world violation: '{0}' is forbidden in lowered TalkDSL code (no System.Reflection, dynamic, Activator.CreateInstance, or unregistered external calls)",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Lowered TalkDSL methods must stay inside the closed world for Native AOT safety and deterministic dispatch.");

    public static readonly DiagnosticDescriptor RenderPurity = new(
        id: RenderPurityId,
        title: "Impure call in TalkDSL render method",
        messageFormat: "Render purity violation: '{0}' is impure (IsPure = false) and cannot be invoked from '{1}'{2}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Methods marked [TalkDslRender] and helpers reachable from them must only invoke pure primitives and pure helpers.",
        customTags: new[] { WellKnownDiagnosticTags.CompilationEnd });

    public static readonly DiagnosticDescriptor NoExternalMutation = new(
        id: NoExternalMutationId,
        title: "External mutation in TalkDSL render method",
        messageFormat: "Render mutation violation: cannot mutate '{0}' inside [TalkDslRender]; only non-escaping local variables/builders may be mutated",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Methods marked [TalkDslRender] must not mutate fields, static state, parameters, or escaping variables.");

    public static readonly DiagnosticDescriptor RenderDeterminism = new(
        id: RenderDeterminismId,
        title: "Nondeterministic operation in TalkDSL render method",
        messageFormat: "Render determinism violation: '{0}' is nondeterministic or schedules background work and is forbidden inside [TalkDslRender]",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Methods marked [TalkDslRender] must be deterministic and cannot read ambient clocks, randomness, environment state, or schedule Task.Run.");
}
