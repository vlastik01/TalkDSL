using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace TalkDSL.Analyzers;

/// <summary>
/// Roslyn IOperation diagnostic analyzer enforcing TalkDSL guardrails TDSL001–TDSL004:
/// - TDSL001: Closed-world (no System.Reflection, dynamic, Activator.CreateInstance, unregistered externals)
/// - TDSL002: Render purity (direct + transitive call-graph enforcement on [TalkDslRender])
/// - TDSL003: No external mutation inside [TalkDslRender] (allows non-escaping local variables/builders)
/// - TDSL004: Determinism inside [TalkDslRender] (no DateTime.Now, Guid.NewGuid, Random, Environment.*, Task.Run)
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TalkDslGuardrailAnalyzer : DiagnosticAnalyzer
{
    public const string RenderAttributeName = "TalkDslRenderAttribute";
    public const string UpdateAttributeName = "TalkDslUpdateAttribute";
    public const string PureAttributeName = "TalkDslPureAttribute";
    public const string PrimitiveAttributeName = "TalkDslPrimitiveAttribute";

    private static readonly HashSet<string> AllowedClosedWorldBclTypes = new(StringComparer.Ordinal)
    {
        "System.Object",
        "System.String",
        "System.Char",
        "System.Boolean",
        "System.Byte",
        "System.SByte",
        "System.Int16",
        "System.UInt16",
        "System.Int32",
        "System.UInt32",
        "System.Int64",
        "System.UInt64",
        "System.Single",
        "System.Double",
        "System.Decimal",
        "System.Math",
        "System.Convert",
        "System.Array",
        "System.Tuple",
        "System.ValueTuple",
        "System.Nullable",
        "System.StringComparer",
        "System.StringComparison",
        "System.Enum",
        "System.Text.StringBuilder",
        "System.Globalization.CultureInfo",
        "System.Globalization.NumberStyles",
        "System.Linq.Enumerable",
        "System.Collections.Generic.List",
        "System.Collections.Generic.Dictionary",
        "System.Collections.Generic.HashSet",
        "System.Collections.Generic.IReadOnlyList",
        "System.Collections.Generic.IReadOnlyDictionary",
        "System.Collections.Generic.IEnumerable",
        "System.Collections.Generic.KeyValuePair",
        "System.Collections.Generic.EqualityComparer",
        "System.Func",
        "System.Action",
        "System.Predicate"
    };

    private static readonly HashSet<string> TrustedRuntimeClassNames = new(StringComparer.Ordinal)
    {
        "TalkDSLRuntime",
        "TalkDSLOption",
        "TalkDSLResult",
        "TalkDSLTask",
        "TalkDSLHttp",
        "TalkDSLLauncher",
        "TalkDSLCmd",
        "TalkDSLCmdRunner",
        "TalkDSLSub",
        "TalkDSLTransition",
        "TalkDSLWidget",
        "TalkDSLSymbol",
        "TalkDSLPrimitives",
        "TalkDSLFlyoutBindings",
        "TalkDSLObject",
        "TalkDSLMVUApp",
        "ComputationBuilder",
        "OptionBuilder",
        "ResultBuilder",
        "ListBuilder",
        "PricingEngineExports",
        "DotNetVault",
        "LocalSyncQueue",
        "Program",
        "AppIrUnit",
        "AppIrOptional",
        "AppIrResult",
        "AppIrErrorKind"
    };

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(
        TalkDslDiagnostics.ClosedWorld,
        TalkDslDiagnostics.RenderPurity,
        TalkDslDiagnostics.NoExternalMutation,
        TalkDslDiagnostics.RenderDeterminism);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationContext =>
        {
            var compilation = compilationContext.Compilation;
            var renderMethods = new ConcurrentBag<IMethodSymbol>();
            var callEdges = new ConcurrentDictionary<IMethodSymbol, ConcurrentBag<(IMethodSymbol Callee, Location CallSite)>>(SymbolEqualityComparer.Default);
            var directImpureSites = new ConcurrentDictionary<IMethodSymbol, ConcurrentBag<(string ImpureTarget, Location Location)>>(SymbolEqualityComparer.Default);
            var reportedDirectRenderPurity = new ConcurrentDictionary<(IMethodSymbol Method, Location Location), byte>();

            compilationContext.RegisterOperationBlockStartAction(blockStart =>
            {
                if (blockStart.OwningSymbol is not IMethodSymbol owningMethod)
                    return;

                var isRender = HasAttribute(owningMethod, RenderAttributeName);
                var isUpdate = HasAttribute(owningMethod, UpdateAttributeName);
                var isPure = HasAttribute(owningMethod, PureAttributeName);
                var isPrimitive = HasAttribute(owningMethod, PrimitiveAttributeName);
                var isLoweredTalkDsl = isRender || isUpdate || isPure || IsUserLoweredTalkDslMethod(owningMethod);

                // Skip trusted generated runtime infrastructure classes (they host the primitives).
                if (isPrimitive || IsTrustedRuntimeType(owningMethod.ContainingType))
                    return;

                if (!isLoweredTalkDsl)
                    return;

                if (isRender)
                    renderMethods.Add(owningMethod);

                var capturedLocals = isRender
                    ? CollectCapturedLocals(blockStart.OperationBlocks)
                    : new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
                var localBuilders = isRender
                    ? CollectFreshLocalBuilders(blockStart.OperationBlocks, capturedLocals)
                    : new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);

                // TDSL001: Flag dynamic parameters or return type on lowered TalkDSL methods.
                if (owningMethod.ReturnType.TypeKind == TypeKind.Dynamic)
                {
                    blockStart.RegisterOperationBlockEndAction(endCtx =>
                        endCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            owningMethod.Locations.FirstOrDefault() ?? Location.None,
                            "dynamic return type")));
                }
                foreach (var p in owningMethod.Parameters)
                {
                    if (p.Type.TypeKind == TypeKind.Dynamic)
                    {
                        var loc = p.Locations.FirstOrDefault() ?? owningMethod.Locations.FirstOrDefault() ?? Location.None;
                        blockStart.RegisterOperationBlockEndAction(endCtx =>
                            endCtx.ReportDiagnostic(Diagnostic.Create(
                                TalkDslDiagnostics.ClosedWorld,
                                loc,
                                $"dynamic parameter '{p.Name}'")));
                    }
                }

                // TDSL001: Dynamic operations + variable declarators typed as dynamic.
                blockStart.RegisterOperationAction(opCtx =>
                {
                    opCtx.ReportDiagnostic(Diagnostic.Create(
                        TalkDslDiagnostics.ClosedWorld,
                        opCtx.Operation.Syntax.GetLocation(),
                        "dynamic dispatch"));
                },
                OperationKind.DynamicInvocation,
                OperationKind.DynamicMemberReference,
                OperationKind.DynamicIndexerAccess,
                OperationKind.DynamicObjectCreation);

                blockStart.RegisterOperationAction(opCtx =>
                {
                    var decl = (IVariableDeclaratorOperation)opCtx.Operation;
                    if (decl.Symbol.Type.TypeKind == TypeKind.Dynamic)
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            decl.Syntax.GetLocation(),
                            $"dynamic local '{decl.Symbol.Name}'"));
                    }
                }, OperationKind.VariableDeclarator);

                // Invocations: TDSL001 (closed-world), TDSL002 (render purity + call graph), TDSL004 (determinism).
                blockStart.RegisterOperationAction(opCtx =>
                {
                    var inv = (IInvocationOperation)opCtx.Operation;
                    var target = inv.TargetMethod;
                    var loc = inv.Syntax.GetLocation();

                    if (SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, compilation.Assembly) &&
                        !IsTrustedRuntimeType(target.ContainingType))
                    {
                        var bag = callEdges.GetOrAdd(owningMethod, _ => new ConcurrentBag<(IMethodSymbol, Location)>());
                        bag.Add((target, loc));
                    }

                    if (isRender && TryGetNondeterministicInvocationName(target, out var nondetName))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.RenderDeterminism,
                            loc,
                            nondetName));
                        return;
                    }

                    if (TryGetPrimitivePurity(target, out var primPure))
                    {
                        if (!primPure)
                        {
                            var impureName = FormatMethodName(target);
                            var sites = directImpureSites.GetOrAdd(owningMethod, _ => new ConcurrentBag<(string, Location)>());
                            sites.Add((impureName, loc));

                            if (isRender)
                            {
                                reportedDirectRenderPurity.TryAdd((owningMethod, loc), 0);
                                opCtx.ReportDiagnostic(Diagnostic.Create(
                                    TalkDslDiagnostics.RenderPurity,
                                    loc,
                                    impureName,
                                    FormatMethodName(owningMethod),
                                    ""));
                            }
                        }
                        return;
                    }

                    if (IsForbiddenReflectionOrActivator(target.ContainingType, target.Name, out var forbiddenReason))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            loc,
                            forbiddenReason));
                        return;
                    }

                    if (!IsAllowedClosedWorldTarget(target, compilation))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            loc,
                            FormatMethodName(target)));
                    }
                }, OperationKind.Invocation);

                // Object creation: TDSL001 (Reflection / unregistered externals) and TDSL004 (new Random()).
                blockStart.RegisterOperationAction(opCtx =>
                {
                    var creation = (IObjectCreationOperation)opCtx.Operation;
                    var type = creation.Type as INamedTypeSymbol;
                    if (type is null) return;
                    var loc = creation.Syntax.GetLocation();

                    if (isRender && IsRandomType(type))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.RenderDeterminism,
                            loc,
                            "new System.Random()"));
                        return;
                    }

                    if (IsSystemReflectionNamespace(type.ContainingNamespace))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            loc,
                            type.ToDisplayString()));
                        return;
                    }

                    if (creation.Constructor is not null && !IsAllowedClosedWorldTarget(creation.Constructor, compilation))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            loc,
                            $"new {type.ToDisplayString()}()"));
                    }
                }, OperationKind.ObjectCreation);

                // Property & field reads: TDSL004 (DateTime.Now, Random.Shared, Environment.*) and TDSL001 (System.Reflection).
                blockStart.RegisterOperationAction(opCtx =>
                {
                    var propRef = (IPropertyReferenceOperation)opCtx.Operation;
                    var prop = propRef.Property;
                    var loc = propRef.Syntax.GetLocation();

                    if (isRender && TryGetNondeterministicPropertyName(prop, out var nondetProp))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.RenderDeterminism,
                            loc,
                            nondetProp));
                        return;
                    }

                    if (IsSystemReflectionNamespace(prop.ContainingType?.ContainingNamespace))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            loc,
                            $"{prop.ContainingType!.ToDisplayString()}.{prop.Name}"));
                    }
                }, OperationKind.PropertyReference);

                blockStart.RegisterOperationAction(opCtx =>
                {
                    var fieldRef = (IFieldReferenceOperation)opCtx.Operation;
                    var field = fieldRef.Field;
                    if (IsSystemReflectionNamespace(field.ContainingType?.ContainingNamespace))
                    {
                        opCtx.ReportDiagnostic(Diagnostic.Create(
                            TalkDslDiagnostics.ClosedWorld,
                            fieldRef.Syntax.GetLocation(),
                            $"{field.ContainingType!.ToDisplayString()}.{field.Name}"));
                    }
                }, OperationKind.FieldReference);

                // TDSL003: No external mutation inside [TalkDslRender].
                if (isRender)
                {
                    blockStart.RegisterOperationAction(opCtx =>
                    {
                        var assign = (ISimpleAssignmentOperation)opCtx.Operation;
                        CheckRenderMutationTarget(opCtx, assign.Target, assign.Syntax.GetLocation(), owningMethod, capturedLocals, localBuilders);
                    }, OperationKind.SimpleAssignment);

                    blockStart.RegisterOperationAction(opCtx =>
                    {
                        var assign = (ICompoundAssignmentOperation)opCtx.Operation;
                        CheckRenderMutationTarget(opCtx, assign.Target, assign.Syntax.GetLocation(), owningMethod, capturedLocals, localBuilders);
                    }, OperationKind.CompoundAssignment);

                    blockStart.RegisterOperationAction(opCtx =>
                    {
                        var inc = (IIncrementOrDecrementOperation)opCtx.Operation;
                        CheckRenderMutationTarget(opCtx, inc.Target, inc.Syntax.GetLocation(), owningMethod, capturedLocals, localBuilders);
                    }, OperationKind.Increment, OperationKind.Decrement);
                }
            });

            // Transitive call-graph verification for TDSL002 across compilation.
            compilationContext.RegisterCompilationEndAction(endCtx =>
            {
                var reportedHelperSites = new HashSet<(IMethodSymbol Helper, Location Loc)>();
                var reportedRenderCallSites = new HashSet<(IMethodSymbol Render, Location CallSite, string Impure)>();

                foreach (var render in renderMethods.Distinct(SymbolEqualityComparer.Default).Cast<IMethodSymbol>())
                {
                    if (!callEdges.TryGetValue(render, out var topCalls))
                        continue;

                    foreach (var (firstCallee, renderCallSite) in topCalls)
                    {
                        var visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default) { render };
                        var queue = new Queue<(IMethodSymbol Node, List<string> Chain)>();
                        queue.Enqueue((firstCallee, new List<string> { FormatMethodName(firstCallee) }));

                        while (queue.Count > 0)
                        {
                            var (curr, chain) = queue.Dequeue();
                            if (!visited.Add(curr))
                                continue;

                            if (directImpureSites.TryGetValue(curr, out var impureList))
                            {
                                foreach (var (impureTarget, helperLoc) in impureList)
                                {
                                    if (!reportedDirectRenderPurity.ContainsKey((curr, helperLoc)) &&
                                        reportedHelperSites.Add((curr, helperLoc)))
                                    {
                                        endCtx.ReportDiagnostic(Diagnostic.Create(
                                            TalkDslDiagnostics.RenderPurity,
                                            helperLoc,
                                            impureTarget,
                                            FormatMethodName(curr),
                                            $" (reachable from render method '{FormatMethodName(render)}')"));
                                    }

                                    if (reportedRenderCallSites.Add((render, renderCallSite, impureTarget)))
                                    {
                                        endCtx.ReportDiagnostic(Diagnostic.Create(
                                            TalkDslDiagnostics.RenderPurity,
                                            renderCallSite,
                                            impureTarget,
                                            FormatMethodName(render),
                                            $" (transitively via {string.Join(" -> ", chain)})"));
                                    }
                                }
                            }

                            if (callEdges.TryGetValue(curr, out var nextCalls))
                            {
                                foreach (var (nextCallee, _) in nextCalls)
                                {
                                    if (!visited.Contains(nextCallee))
                                    {
                                        var nextChain = new List<string>(chain) { FormatMethodName(nextCallee) };
                                        queue.Enqueue((nextCallee, nextChain));
                                    }
                                }
                            }
                        }
                    }
                }
            });
        });
    }

    private static void CheckRenderMutationTarget(
        OperationAnalysisContext opCtx,
        IOperation target,
        Location location,
        IMethodSymbol owningMethod,
        HashSet<ILocalSymbol> capturedLocals,
        HashSet<ILocalSymbol> localBuilders)
    {
        // Discard assignments (`_ = expr;`) do not mutate any state.
        if (target is IDiscardOperation)
            return;

        if (target is ILocalReferenceOperation localRef)
        {
            // Mutating an outer local from inside any nested lambda/local function is always forbidden.
            if (IsMutatedAcrossNestedFunction(target, localRef.Local.ContainingSymbol))
            {
                opCtx.ReportDiagnostic(Diagnostic.Create(
                    TalkDslDiagnostics.NoExternalMutation,
                    location,
                    $"captured/external local '{localRef.Local.Name}'"));
                return;
            }

            // Allow mutating a non-escaping local declared in the current method/IIFE.
            if (!capturedLocals.Contains(localRef.Local))
            {
                return;
            }

            opCtx.ReportDiagnostic(Diagnostic.Create(
                TalkDslDiagnostics.NoExternalMutation,
                location,
                $"captured/external local '{localRef.Local.Name}'"));
            return;
        }

        if (target is IPropertyReferenceOperation propRef)
        {
            if (propRef.Instance is not null &&
                IsOwnedByLocalBuilder(propRef.Instance, localBuilders, capturedLocals))
            {
                return;
            }

            var targetName = propRef.Property.IsStatic
                ? $"{propRef.Property.ContainingType.Name}.{propRef.Property.Name}"
                : $"{propRef.Instance?.Syntax}.{propRef.Property.Name}";
            opCtx.ReportDiagnostic(Diagnostic.Create(
                TalkDslDiagnostics.NoExternalMutation,
                location,
                targetName));
            return;
        }

        if (target is IArrayElementReferenceOperation arrRef)
        {
            if (IsOwnedByLocalBuilder(arrRef.ArrayReference, localBuilders, capturedLocals))
            {
                return;
            }

            opCtx.ReportDiagnostic(Diagnostic.Create(
                TalkDslDiagnostics.NoExternalMutation,
                location,
                arrRef.Syntax.ToString()));
            return;
        }

        if (target is IFieldReferenceOperation fieldRef)
        {
            if (IsInsideObjectInitializer(target))
                return;

            var name = fieldRef.Field.IsStatic
                ? $"{fieldRef.Field.ContainingType.Name}.{fieldRef.Field.Name}"
                : $"field '{fieldRef.Field.Name}'";
            opCtx.ReportDiagnostic(Diagnostic.Create(
                TalkDslDiagnostics.NoExternalMutation,
                location,
                name));
            return;
        }

        if (target is IParameterReferenceOperation paramRef)
        {
            opCtx.ReportDiagnostic(Diagnostic.Create(
                TalkDslDiagnostics.NoExternalMutation,
                location,
                $"parameter '{paramRef.Parameter.Name}'"));
            return;
        }

        if (IsInsideObjectInitializer(target))
            return;

        opCtx.ReportDiagnostic(Diagnostic.Create(
            TalkDslDiagnostics.NoExternalMutation,
            location,
            target.Syntax.ToString()));
    }

    private static bool IsInsideObjectInitializer(IOperation target)
    {
        for (var curr = target.Parent; curr is not null; curr = curr.Parent)
        {
            if (curr.Kind == OperationKind.ObjectOrCollectionInitializer)
                return true;
            if (curr.Kind is OperationKind.Block or OperationKind.AnonymousFunction or OperationKind.LocalFunction)
                return false;
        }
        return false;
    }

    private static bool IsOwnedByLocalBuilder(
        IOperation receiver,
        HashSet<ILocalSymbol> localBuilders,
        HashSet<ILocalSymbol> capturedLocals)
    {
        var curr = UnwrapConversion(receiver);
        while (curr is IPropertyReferenceOperation pr && pr.Instance is not null)
            curr = UnwrapConversion(pr.Instance);
        while (curr is IFieldReferenceOperation fr && fr.Instance is not null)
            curr = UnwrapConversion(fr.Instance);

        return curr is ILocalReferenceOperation lr &&
               localBuilders.Contains(lr.Local) &&
               !capturedLocals.Contains(lr.Local);
    }

    private static bool IsMutatedAcrossNestedFunction(IOperation target, ISymbol localContainingSymbol)
    {
        for (var curr = target.Parent; curr is not null; curr = curr.Parent)
        {
            if (curr is IAnonymousFunctionOperation anon)
                return !SymbolEqualityComparer.Default.Equals(anon.Symbol, localContainingSymbol);
            if (curr is ILocalFunctionOperation lf)
                return !SymbolEqualityComparer.Default.Equals(lf.Symbol, localContainingSymbol);
        }
        return false;
    }

    private static bool IsImmediatelyInvokedLambda(IAnonymousFunctionOperation anon)
    {
        var curr = anon.Parent;
        while (curr is IDelegateCreationOperation or IConversionOperation or IParenthesizedOperation)
            curr = curr.Parent;
        return curr is IInvocationOperation inv &&
               inv.Instance is not null &&
               (ReferenceEquals(inv.Instance, anon.Parent) || inv.Instance.DescendantsAndSelf().Contains(anon));
    }

    private static HashSet<ILocalSymbol> CollectCapturedLocals(ImmutableArray<IOperation> blocks)
    {
        var captured = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
        foreach (var root in blocks)
        {
            foreach (var op in root.DescendantsAndSelf())
            {
                if (op is IAnonymousFunctionOperation anon)
                {
                    // Immediately-invoked lambdas (`((Func<object?>)(() => ...))()`) emitted for TalkDSL cascades
                    // never escape the render stack frame.
                    if (IsImmediatelyInvokedLambda(anon))
                        continue;

                    foreach (var inner in anon.Descendants())
                    {
                        if (inner is ILocalReferenceOperation lr &&
                            !SymbolEqualityComparer.Default.Equals(lr.Local.ContainingSymbol, anon.Symbol))
                        {
                            captured.Add(lr.Local);
                        }
                    }
                }
                else if (op is ILocalFunctionOperation lf)
                {
                    foreach (var inner in lf.Descendants())
                    {
                        if (inner is ILocalReferenceOperation lr &&
                            !SymbolEqualityComparer.Default.Equals(lr.Local.ContainingSymbol, lf.Symbol))
                        {
                            captured.Add(lr.Local);
                        }
                    }
                }
            }
        }
        return captured;
    }

    private static HashSet<ILocalSymbol> CollectFreshLocalBuilders(
        ImmutableArray<IOperation> blocks,
        HashSet<ILocalSymbol> capturedLocals)
    {
        var builders = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
        var disqualified = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);

        foreach (var root in blocks)
        {
            foreach (var op in root.DescendantsAndSelf())
            {
                if (op is IVariableDeclaratorOperation decl &&
                    decl.Initializer?.Value is { } initVal &&
                    IsFreshAllocation(UnwrapConversion(initVal)) &&
                    !capturedLocals.Contains(decl.Symbol))
                {
                    builders.Add(decl.Symbol);
                }

                if (op is ISimpleAssignmentOperation assign &&
                    assign.Target is ILocalReferenceOperation lr &&
                    !IsFreshAllocation(UnwrapConversion(assign.Value)))
                {
                    disqualified.Add(lr.Local);
                }
            }
        }

        builders.ExceptWith(disqualified);
        return builders;
    }

    private static IOperation UnwrapConversion(IOperation op)
    {
        while (op is IConversionOperation conv)
            op = conv.Operand;
        return op;
    }

    private static bool IsFreshAllocation(IOperation op)
        => op.Kind is OperationKind.ObjectCreation or OperationKind.ArrayCreation or OperationKind.CollectionExpression;

    private static bool HasAttribute(ISymbol symbol, string attributeName)
        => symbol.GetAttributes().Any(a =>
            string.Equals(a.AttributeClass?.Name, attributeName, StringComparison.Ordinal));

    private static bool TryGetPrimitivePurity(IMethodSymbol method, out bool isPure)
    {
        foreach (var attr in method.GetAttributes())
        {
            if (!string.Equals(attr.AttributeClass?.Name, PrimitiveAttributeName, StringComparison.Ordinal))
                continue;

            foreach (var kv in attr.NamedArguments)
            {
                if (string.Equals(kv.Key, "IsPure", StringComparison.Ordinal) && kv.Value.Value is bool b)
                {
                    isPure = b;
                    return true;
                }
            }

            if (attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is bool cb)
            {
                isPure = cb;
                return true;
            }

            isPure = false;
            return true;
        }

        isPure = false;
        return false;
    }

    private static bool IsUserLoweredTalkDslMethod(IMethodSymbol method)
    {
        var type = method.ContainingType;
        if (type is null || IsTrustedRuntimeType(type))
            return false;

        for (var bt = type.BaseType; bt is not null; bt = bt.BaseType)
        {
            if (bt.Name is "TalkDSLObject" or "TalkDSLMVUApp" or "SmalltalkDynamicObject" or "SmalltalkMVUAppBase")
                return true;
        }

        return false;
    }

    private static bool IsTrustedRuntimeType(INamedTypeSymbol? type)
    {
        if (type is null) return false;
        return TrustedRuntimeClassNames.Contains(type.Name);
    }

    private static bool IsSystemReflectionNamespace(INamespaceSymbol? ns)
    {
        if (ns is null || ns.IsGlobalNamespace) return false;
        var full = ns.ToDisplayString();
        return full.Equals("System.Reflection", StringComparison.Ordinal) ||
               full.StartsWith("System.Reflection.", StringComparison.Ordinal);
    }

    private static bool IsForbiddenReflectionOrActivator(INamedTypeSymbol? containingType, string methodName, out string reason)
    {
        reason = "";
        if (containingType is null) return false;

        if (IsSystemReflectionNamespace(containingType.ContainingNamespace))
        {
            reason = $"{containingType.ToDisplayString()}.{methodName}";
            return true;
        }

        var fullType = containingType.ToDisplayString();
        if (fullType == "System.Activator" && methodName == "CreateInstance")
        {
            reason = "System.Activator.CreateInstance";
            return true;
        }

        if (fullType == "System.Type" &&
            methodName is "GetMethod" or "GetMethods" or "GetProperty" or "GetProperties" or "GetField" or "GetFields" or "GetConstructor" or "InvokeMember")
        {
            reason = $"System.Type.{methodName}";
            return true;
        }

        return false;
    }

    private static bool IsAllowedClosedWorldTarget(IMethodSymbol target, Compilation compilation)
    {
        if (SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, compilation.Assembly))
            return true;

        if (TryGetPrimitivePurity(target, out _))
            return true;

        var containing = target.ContainingType;
        if (containing is null)
            return false;

        if (IsSystemReflectionNamespace(containing.ContainingNamespace))
            return false;

        var original = containing.OriginalDefinition;
        var ns = original.ContainingNamespace?.ToDisplayString() ?? "";
        var key = string.IsNullOrEmpty(ns) ? original.Name : $"{ns}.{original.Name}";

        return AllowedClosedWorldBclTypes.Contains(key);
    }

    private static bool IsRandomType(INamedTypeSymbol type)
    {
        var full = type.ToDisplayString();
        return full is "System.Random" or "System.Security.Cryptography.RandomNumberGenerator";
    }

    private static bool TryGetNondeterministicInvocationName(IMethodSymbol target, out string name)
    {
        name = "";
        var type = target.ContainingType;
        if (type is null) return false;
        var full = type.ToDisplayString();

        if (full == "System.Guid" && target.Name == "NewGuid")
        {
            name = "System.Guid.NewGuid()";
            return true;
        }

        if (IsRandomType(type))
        {
            name = $"{full}.{target.Name}()";
            return true;
        }

        if (full == "System.Environment")
        {
            name = $"System.Environment.{target.Name}()";
            return true;
        }

        if ((full == "System.Threading.Tasks.Task" && target.Name == "Run") ||
            (full == "System.Threading.Tasks.TaskFactory" && target.Name == "StartNew"))
        {
            name = $"{full}.{target.Name}()";
            return true;
        }

        return false;
    }

    private static bool TryGetNondeterministicPropertyName(IPropertySymbol prop, out string name)
    {
        name = "";
        var type = prop.ContainingType;
        if (type is null) return false;
        var full = type.ToDisplayString();

        if ((full == "System.DateTime" && prop.Name is "Now" or "UtcNow" or "Today") ||
            (full == "System.DateTimeOffset" && prop.Name is "Now" or "UtcNow"))
        {
            name = $"{full}.{prop.Name}";
            return true;
        }

        if (full == "System.Random" && prop.Name == "Shared")
        {
            name = "System.Random.Shared";
            return true;
        }

        if (full == "System.Environment")
        {
            name = $"System.Environment.{prop.Name}";
            return true;
        }

        return false;
    }

    private static string FormatMethodName(IMethodSymbol method)
        => method.ContainingType is not null
            ? $"{method.ContainingType.Name}.{method.Name}"
            : method.Name;
}
