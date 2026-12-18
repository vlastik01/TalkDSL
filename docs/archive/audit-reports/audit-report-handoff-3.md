# TalkDSL guardrail audit: stale names, glob gaps, rule overlap, proposed fixes

**Scope:** I read `handoff-cursor-architecture.md`, all 17 files in `.cursor/rules/*.mdc`, `.cursor/skills/talkdsl-new-primitive/SKILL.md`, `src/St2Native.Core/{AppIr,Primitives,Analyzers}/**`, `src/TalkDSL.Analyzers/**`, `AppIrPrimitiveLoweringEmitter.cs`, `SelectorMapper.cs`, and the relevant parts of `CSharpEmitter.cs` and the tests. There is no `CLAUDE.md` or `AGENTS.md`. I modified no files.

## 1. Collisions and stale names

| # | Finding | Evidence |
|---|---|---|
| 1.1 | **No SmallSharp collision.** The name appears nowhere in `.cursor/`, `src/`, or `tests/`. It only shows up in the untracked `audit-report-handoff*.{md,html}` files and in the prompt text inside `audit-talkdsl-handoff.sh`. | Grep, excluding `docs/archive/` |
| 1.2 | **Two producers emit `TDSL001` and `TDSL002` with different meanings.** For `PrimitiveContractValidator`, `TDSL001` means "unregistered primitive selector". For the Roslyn analyzer, `TDSL001` means a closed-world violation (reflection, `dynamic`, non-allow-listed BCL). Only the Roslyn IDs are in `AnalyzerReleases.Shipped.md`. The rule documents the overlap, but a single ID still cannot be filtered or suppressed per producer. | `PrimitiveContractValidator.cs` lines 165 and 249; `TalkDslDiagnostics.cs` lines 9–12 |
| 1.3 | **Attribute names are consistent.** The emitter, `CSharpEmitter.ResolveMethodMarkerAttribute`, and the analyzer constants all use `TalkDslRender`, `TalkDslUpdate`, `TalkDslPure` and `TalkDslPrimitive` (`Dsl`). The runtime classes use `TalkDSL*` (`TalkDSLPrimitives`, `TalkDSLRuntime`). That casing split is intentional and the rule already warns about it. | `AppIrPrimitiveLoweringEmitter.cs` lines 78–90; `TalkDslGuardrailAnalyzer.cs` lines 22–25 |
| 1.4 | **The documented default interop name always fails validation.** The default is `io.talkdsl.interop.<Receiver>.<Selector>` with `:` replaced by `_`. `QualifiedNamePattern` requires every middle segment to start lowercase and the last segment to start uppercase. A default like `io.talkdsl.interop.Foo.bar_` breaks both, so `TDSL_PRIM_CONTRACT` fires and `ValidateOrThrow` stops C# emit for any new mapping that has no `qualifiedName`. This stays hidden today only because every `SampleApp` mapping duplicates a built-in and gets skipped. | `CanonicalPrimitiveCatalog.cs` lines 120–122; `PrimitiveContractValidator.cs` lines 46–48 |
| 1.5 | **Receiver-name casing collision.** `FromInteropConfig` dedupes with `ToLowerInvariant()` and `OrdinalIgnoreCase`, but lookups (`CallKeyComparer`, `IsPrimitiveReceiver`) are ordinal. An override such as `"receiverType": "http"` with a `qualifiedName` removes the built-in `Http get:` and registers `http get:`. After that, `.st` code calling `Http get:` reports `TDSL001` "unregistered". | `CanonicalPrimitiveCatalog.cs` lines 61–82 and 418–428 |
| 1.6 | **Inconsistent domain name:** `io.talkdsl.screen.ScreenPlatform`, while the other Screen contracts use `io.talkdsl.ui.*`. | `CanonicalPrimitiveCatalog.cs` line 371 |
| 1.7 | **`ExecutionMode` does not match the binding:** `io.talkdsl.sync.EnqueueRecord` is `Async` in the catalog, but the C#, Swift and Kotlin bindings are synchronous (`AppIrResult<string>`, not `Task<…>`). | `CanonicalPrimitiveCatalog.cs` line 410 vs. `AppIrPrimitiveLoweringEmitter.cs` lines 166–172 |
| 1.8 | **The skill and rule overstate lowering.** The primitive bindings in `EmitCSharp`, `EmitSwift` and `EmitKotlin` are hand-written raw strings; only `RegisteredContracts` comes from the catalog. Swift and Kotlin have no `async` or `suspend` bindings and no HTTP, picker or speech bindings, yet skill step 4 says `async` / `suspend` are generated for `Async`. Primitive call sites are also lowered in `CSharpTranspiler.cs` (lines 2847–2851), which neither the rule nor the skill mentions. | `AppIrPrimitiveLoweringEmitter.cs` |
| 1.9 | **Wrong package name in the handoff.** Phase 4 cites `Microsoft.CodeAnalysis.CSharp.Testing`; the project references `Microsoft.CodeAnalysis.CSharp.Analyzer.Testing` 1.1.4. | `tests/St2Native.Core.Tests/St2Native.Core.Tests.csproj` line 9 |
| 1.10 | **Broad analyzer trust prefix.** `IsTrustedRuntimeType` trusts any type whose name starts with `AppIr`, so a user class named `AppIrFoo` would skip every TDSL check. | `TalkDslGuardrailAnalyzer.cs` line 704 |

## 2. Path and glob mismatches in `talkdsl-appir-primitives.mdc`

Every glob in the rule resolves: there are 5 `talkdsl.interop.json` files, and all listed emitters and tests exist. The gaps are files the rule should cover but doesn't, plus heavy overlap with other rules:

| # | Issue |
|---|---|
| 2.1 | `src/St2Native.Core/Emitters/CSharpTranspiler.cs` is missing. It lowers primitive sends to `TalkDSLPrimitives.*(...).Value`. |
| 2.2 | `src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs` is named in the rule body ("reuses the Kotlin output") but is not in the globs. |
| 2.3 | `src/St2Native.Core/Workspace/SmalltalkWorkspace.cs` is missing. It builds `PrimitiveCatalog` through `FromInteropConfig`. |
| 2.4 | `src/TalkDSL.Analyzers/*.cs` and `*.md` leave out `TalkDSL.Analyzers.csproj`, where package and release-tracking changes happen. |
| 2.5 | Overlap: editing `SwiftEmitter.cs` also attaches `talkdsl-host-parity`, `talkdsl-standalone-swift`, `talkdsl-mvu-animation` and `talkdsl-flyout`, five rules in total. `**/talkdsl.interop.json` also attaches `talkdsl-flyout`. |
| 2.6 | Rule body: "four places" for a new `AppIrErrorKind` is correct, but it doesn't say the numeric values in the emitted C# enum must match `AppIrPrimitiveContract.cs`. |

## 3. Rule overlaps and context bloat in `alwaysApply` rules

There are five `alwaysApply: true` rules: `no-create-pr`, `talkdsl-core`, `talkdsl-dsl`, `talkdsl-host-reuse` and `talkdsl-no-reflection-emit`.

| # | Overlap or bloat |
|---|---|
| 3.1 | **`talkdsl-dsl` and `talkdsl-core` repeat the MVU boundary.** Both say "state only in `update:model:`" and "`view:dispatch:` stays declarative with no mutation". |
| 3.2 | **The `## Git` section in `talkdsl-dsl` repeats `no-create-pr.mdc` and `talkdsl-git-pr-workflow.mdc`** ("no `feat/*` branches" and the PR policy). That makes three statements of one policy, two of them always on. |
| 3.3 | **`talkdsl-no-reflection-emit` (about 45 lines) is always on but only matters for Kotlin and Swift emit.** It belongs under `Emitters/**` and `Generated/**` globs. `talkdsl-core` and `talkdsl-no-reflection-emit` also point at each other. |
| 3.4 | **`talkdsl-host-reuse` is always on but only matters for host UI code** (Live/Avalonia, desktop/Compose/SwiftUI emitters). Every `.st`, analyzer or AppIr task pays for it. |
| 3.5 | **The "Interpreter and emitter parity" section of `talkdsl-dsl` overlaps `talkdsl-host-parity`,** which is already glob-scoped. |
| 3.6 | Outside the always-on set: `maui-look-and-feel`, `maui-migration-closeout` and `maui-migration-generic-fixes` have identical globs, so all three load together. `sibling-app-repositories` (`tests/**`) attaches to the AppIr and analyzer tests too. |

## 4. Proposed fixes

None of these have been applied. The C# changes in sections 4.7–4.10 require `dotnet test` afterwards, per `talkdsl-core.mdc`.

### 4.1 `.cursor/rules/talkdsl-appir-primitives.mdc`: frontmatter globs

Replace the `globs:` line with:

```yaml
globs: src/St2Native.Core/AppIr/**,src/St2Native.Core/Primitives/**,src/St2Native.Core/Analyzers/**,src/TalkDSL.Analyzers/*.cs,src/TalkDSL.Analyzers/*.md,src/TalkDSL.Analyzers/*.csproj,src/St2Native.Core/Emitters/AppIrPrimitiveLoweringEmitter.cs,src/St2Native.Core/Emitters/SelectorMapper.cs,src/St2Native.Core/Emitters/CSharpEmitter.cs,src/St2Native.Core/Emitters/CSharpTranspiler.cs,src/St2Native.Core/Emitters/SwiftEmitter.cs,src/St2Native.Core/Emitters/KotlinEmitter.cs,src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs,src/St2Native.Core/Workspace/SmalltalkWorkspace.cs,tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs,tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs,**/talkdsl.interop.json
```

### 4.2 `.cursor/rules/talkdsl-appir-primitives.mdc`: body corrections

Replace the error-kind bullet (Schema section) with:

```markdown
- `errorKinds` is a closed subset of `AppIrErrorKind`. A new kind must be added in **four** places in one change, keeping the same numeric value: `AppIr/AppIrPrimitiveContract.cs`, and the emitted enums in `AppIrPrimitiveLoweringEmitter.EmitCSharp`, `EmitSwift` (`case camelCase`) and `EmitKotlin` (`UPPER_SNAKE`).
```

Replace the Interop bullet (Registration section) with:

```markdown
- Interop: `talkdsl.interop.json` mappings (`SelectorMappingRule`, loaded by `SelectorMapper`) merge via `CanonicalPrimitiveCatalog.FromInteropConfig`. The default name is `io.talkdsl.interop.<receiver lowercased>.<Selector with first letter uppercased, ':' → '_'>` unless `qualifiedName` is set; it must match `PrimitiveContractValidator.QualifiedNamePattern`. Receiver matching for overrides is case-insensitive, and the override keeps the built-in receiver casing. Defaults: `isPure` = **false**, `inputTypes` / `outputType` = `String`, `executionMode` = `Sync`, `errorKinds` = `InvalidArgument`.
```

Replace the whole `## Lowering (same change)` section with:

```markdown
## Lowering (same change)
- `AppIrPrimitiveLoweringEmitter`: `MapCSharpType` → `AppIrResult<T>`, `MapSwiftType` → `Result<T, AppIrError>`, `MapKotlinType` → `AppIrResult<T>`. Binding bodies in `EmitCSharp` / `EmitSwift` / `EmitKotlin` are hand-written raw strings; only `RegisteredContracts` is generated from the catalog. Add the binding to each target by hand and keep `ExecutionMode` consistent (`Async` → `Task<AppIrResult<T>>` / `async` / `suspend`).
- Call-site lowering for C# lives in `CSharpTranspiler` (`TalkDSLPrimitives.<Name>(...).Value`). Wired through `CSharpEmitter`, `SwiftEmitter` and `KotlinEmitter` (`KotlinAndroidEmitter` reuses the Kotlin output; Standalone brand maps `TalkDSLPrimitives` → `AppPrimitives`).
- Update `AppIrPrimitiveContractTests` and, when attributes or purity change, `TalkDslGuardrailAnalyzerTests`.
```

If you adopt section 4.8, also replace the Diagnostics header and first bullet with:

```markdown
## Diagnostics
- `PrimitiveContractValidator` (pre-emit, Smalltalk line, reads `contract.IsPure` from the catalog): `TDSL_PRIM_CONTRACT`, `TDSL_PRIM_ARITY`, `TDSL_PRIM_TYPE`, `TDSL_PRIM_UNREGISTERED` (unknown primitive selector), `TDSL_PRIM_PURITY` (impure primitive reachable from `view:dispatch:` / `render:` through `self` sends).
```

### 4.3 `.cursor/skills/talkdsl-new-primitive/SKILL.md`: step 4

```markdown
4. **Lower all targets** (hand-written bindings; only `RegisteredContracts` is generated):
   - C#: add a static binding in `AppIrPrimitiveLoweringEmitter.EmitCSharp` returning `AppIrResult<T>` (`Task<AppIrResult<T>>` for `Async`), tagged `[TalkDslPrimitive(IsPure = <bool>)]`; add the call-site lowering in `CSharpTranspiler`. No reflection or `dynamic`.
   - Swift (`EmitSwift`): `Result<T, AppIrError>`, `async` for `Async`.
   - Kotlin (`EmitKotlin`): `AppIrResult<T>` sealed class, `suspend` for `Async`.
```

If you adopt section 4.8, replace "`PrimitiveContractValidator` `TDSL002`" in step 3 and "validator purity (`TDSL002`)" in step 5 with `TDSL_PRIM_PURITY`.

### 4.4 `handoff-cursor-architecture.md`

Line 37 (Phase 4): replace the package-name parenthetical with:

```markdown
- [x] Add positive and negative analyzer unit tests (`Microsoft.CodeAnalysis.CSharp.Analyzer.Testing`) covering `TDSL001`–`TDSL004`, including local builder mutations and transitive helper purity.
```

Line 7: if you adopt section 4.8, change "its own `TDSL001` unregistered-selector / `TDSL002` impure-in-render" to "`TDSL_PRIM_UNREGISTERED` / `TDSL_PRIM_PURITY`".

### 4.5 `.cursor/rules/talkdsl-dsl.mdc`: remove duplication

- Delete the whole `## Git` section (two lines). `no-create-pr.mdc` and `talkdsl-git-pr-workflow.mdc` already cover it.
- Replace the `## MVU boundaries` bullets with a single line:

```markdown
## MVU boundaries
- See `talkdsl-core.mdc` for purity rules; examples below show the idioms.
```

- Optionally scope the rule instead of always applying it:

```yaml
---
description: TalkDSL MVU DSL conventions (update/view boundaries, match:, immutable updates, cascades, interpreter/emitter parity).
globs: **/*.st,src/St2Native.Core/Parsing/**,src/St2Native.Core/Interpreter/**,src/St2Native.Core/Emitters/**
alwaysApply: false
---
```

### 4.6 Scope the two always-on host and emit rules

`.cursor/rules/talkdsl-no-reflection-emit.mdc` frontmatter:

```yaml
---
description: Ban reflection in emitted native code (Kotlin + Swift Standalone MVU/UDF/ViewModel runtimes).
globs: src/St2Native.Core/Emitters/**,**/Generated/**
alwaysApply: false
---
```

`.cursor/rules/talkdsl-host-reuse.mdc` frontmatter:

```yaml
---
description: Host widgets by reusing the platform control, then its properties, then the closest subclass or style.
globs: src/SmalltalkBrowser/**,src/St2Native.Core/Emitters/CSharpDesktopEmitter.cs,src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs,src/St2Native.Core/Emitters/SwiftEmitter.cs,src/St2Native.Core/Emitters/Standalone*.cs,**/TalkDSLDesktopRuntime.cs
alwaysApply: false
---
```

`.cursor/rules/talkdsl-core.mdc`: if you adopt section 4.8, replace line 20 with:

```markdown
- After modifying any `.st` file, compiler pass, emitter, `AppIr` / `Primitives`, or `src/TalkDSL.Analyzers`, run `dotnet test` and fix any Roslyn `TDSL001`–`TDSL004` or validator `TDSL_PRIM_*` diagnostics before completing the task.
```

### 4.7 `src/St2Native.Core/Primitives/CanonicalPrimitiveCatalog.cs`: fixes 1.4 and 1.5

Replace lines 74–80:

```csharp
            var contract = BuildContractFromInteropRule(rule);
            if (seen.Contains(key))
            {
                var existing = merged.First(c =>
                    string.Equals(c.ReceiverType, rule.ReceiverType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(c.Selector, rule.Selector, StringComparison.Ordinal));
                contract = contract with { ReceiverType = existing.ReceiverType };
                merged.Remove(existing);
            }
```

Replace lines 120–122:

```csharp
        var qname = string.IsNullOrWhiteSpace(rule.QualifiedName)
            ? DefaultInteropQualifiedName(rule.ReceiverType, rule.Selector)
            : rule.QualifiedName.Trim();
```

Add this next to `BuildContractFromInteropRule`:

```csharp
    private static string DefaultInteropQualifiedName(string receiverType, string selector)
    {
        var name = selector.Replace(':', '_');
        return $"io.talkdsl.interop.{receiverType.ToLowerInvariant()}.{char.ToUpperInvariant(name[0])}{name[1..]}";
    }
```

Fix 1.6, line 371:

```csharp
            qualifiedName: "io.talkdsl.ui.ScreenPlatform",
```

Fix 1.7, line 410 (pick one): either set the catalog to `executionMode: AppIrExecutionMode.Sync,` or make the three bindings async. Changing the catalog is the smaller change.

### 4.8 `src/St2Native.Core/Primitives/PrimitiveContractValidator.cs`: split the shared IDs (recommended)

Line 165: `"TDSL001",` becomes:

```csharp
                            "TDSL_PRIM_UNREGISTERED",
```

Line 249: `"TDSL002",` becomes:

```csharp
                            "TDSL_PRIM_PURITY",
```

Then in `tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs`, replace lines 149–150:

```csharp
        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_PURITY" && d.PrimitiveQualifiedName == "io.talkdsl.os.Env");
        Assert.Contains(diags, d => d.Code == "TDSL_PRIM_PURITY" && d.PrimitiveQualifiedName == "io.talkdsl.http.Get" && d.Message.Contains("transitively", StringComparison.Ordinal));
```

### 4.9 `src/TalkDSL.Analyzers/TalkDslGuardrailAnalyzer.cs`: narrow the `AppIr` trust (optional hardening)

Delete line 704:

```csharp
        if (type.Name.StartsWith("AppIr", StringComparison.Ordinal)) return true;
```

Then add these to `TrustedRuntimeClassNames`, after `"Program"`:

```csharp
        "Program",
        "AppIrUnit",
        "AppIrOptional",
        "AppIrResult",
        "AppIrErrorKind"
```

### 4.10 Tests to add alongside sections 4.7 and 4.8

Add these to `AppIrPrimitiveContractTests`:

- An interop mapping with no `qualifiedName` (for example `Foo` / `bar:`) should produce no `TDSL_PRIM_CONTRACT` diagnostic, and its name should equal `io.talkdsl.interop.foo.Bar_`.
- An override `{ "receiverType": "http", "selector": "get:", "qualifiedName": "io.talkdsl.http.Get" }` should still resolve through `TryGetByCall("Http", "get:")`.
