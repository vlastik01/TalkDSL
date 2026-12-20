# TalkDSL guardrail audit (rules, skill, handoff, analyzers, AppIr)

Scope: `handoff-cursor-architecture.md` (the only root handoff), `.cursor/rules/*.mdc`, `.cursor/skills/talkdsl-new-primitive/SKILL.md`, two user-level rules in `~/.cursor/rules/`, `src/TalkDSL.Analyzers/*`, `src/St2Native.Core/{AppIr,Primitives,Analyzers}/*`, `AppIrPrimitiveLoweringEmitter.cs`, and the marker-attribute code in `CSharpEmitter.cs`. There is no `CLAUDE.md` or `AGENTS.md`. Nothing was modified. Rule word counts were not measured because the shell call was rejected.

## 1. Collisions and stale names

| # | Finding | Where | Severity |
|---|---|---|---|
| 1.1 | **`SmallSharp` still appears** in the descriptions of the two user-level rules: "TalkDSL / SmallSharp …". The repo's own rules and source never use it. | `~/.cursor/rules/talkdsl-host-chrome.mdc`, `~/.cursor/rules/talkdsl-mvu-animation.mdc` | Medium |
| 1.2 | **Same rule names at two levels, with different content.** The user-level `talkdsl-mvu-animation.mdc` lists 5 animation kinds; the workspace copy adds `#slideInFromRight` and `#slideInFromLeft` plus the NavigationPage mapping. The user-level `talkdsl-host-chrome.mdc` leaves out the Flyout slide and `onDismiss` details. Whichever loads, they can disagree. | `~/.cursor/rules/*` vs `.cursor/rules/*` | High |
| 1.3 | **`TDSL001` and `TDSL002` each have two producers with different meanings.** `PrimitiveContractValidator` (Smalltalk-level) emits `TDSL001` for "unregistered primitive selector" and `TDSL002` for an impure primitive reachable through `self` sends. Roslyn `TalkDslGuardrailAnalyzer` emits `TDSL001` for closed-world C# violations and `TDSL002` for impure `[TalkDslPrimitive]` calls. `AnalyzerReleases.Shipped.md` only tracks the Roslyn ones. The rule mentions both, but the handoff and `talkdsl-core.mdc` describe `TDSL001`–`TDSL004` as Roslyn-only. | `PrimitiveContractValidator.cs` L165, L249; `TalkDslDiagnostics.cs` | Medium (documentation) |
| 1.4 | **The skill wrongly says the validator reads the attribute.** It claims `[TalkDslPrimitive(IsPure=…)]` is what lets "the `PrimitiveContractValidator` `TDSL002` see it." In fact the validator reads `contract.IsPure` from `CanonicalPrimitiveCatalog`; only Roslyn reads the attribute. | `SKILL.md` step 3 | Medium |
| 1.5 | **`[TalkDslPure]` is presented as a purity key, but it isn't enforced.** In the analyzer, `TalkDslPure` only marks a method as lowered code (so `TDSL001` applies). A `[TalkDslPure]` method may call impure primitives, mutate fields, or read `DateTime.Now` unless it is reachable from `[TalkDslRender]`. `CSharpEmitter.ResolveMethodMarkerAttribute` also tags whole protocols (`accessing`, `converting`, `helpers`, …) with it. | `TalkDslGuardrailAnalyzer.cs` L121–125; `CSharpEmitter.cs` L399 | Medium |
| 1.6 | **`talkdsl-core.mdc` claims more than the analyzers check.** It says "helpers reachable from [render] must be pure and deterministic (no … field/global mutation, no `DateTime.Now` …)". Only `TDSL002` is checked transitively. `TDSL003` and `TDSL004` only inspect the `[TalkDslRender]` body. The validator's call graph follows `self` sends only. | `talkdsl-core.mdc` L15 | Medium |
| 1.7 | **The error-enum instruction is incomplete.** The rule and skill say a new `AppIrErrorKind` goes in `AppIrPrimitiveContract.cs` "and in `EmitCSharp`". There are also copies in `EmitSwift` (`enum AppIrErrorKind: String…`, L294) and `EmitKotlin` (`enum class AppIrErrorKind`, L393). | rule L23; `SKILL.md` step 1 | High (silent target drift) |
| 1.8 | **Two casing styles in one namespace.** Marker attributes are `TalkDsl*` (`TalkDslRenderAttribute`), while runtime types are `TalkDSL*` (`TalkDSLRuntime`, `TalkDSLPrimitives`). Matching is ordinal, so a `TalkDSLRender` typo would silently disable enforcement. | analyzer L22–25, L70–95 | Low |
| 1.9 | **Overly broad trusted-type list.** `IsTrustedRuntimeType` skips any type whose name starts with `AppIr`, plus sample/app names (`PricingEngineExports`, `DotNetVault`, `LocalSyncQueue`, `Program`). A user `.st` class named `Program` or `AppIrFoo` would get no analysis at all. | analyzer L70–95, L700–706 | Low/Medium |
| 1.10 | **Stale glob description in the handoff.** Phase 1 says `talkdsl-appir-primitives.mdc` is "scoped to `**/AppIr/**` and `**/Primitives/**`". The rule now has 13 explicit paths. | `handoff-cursor-architecture.md` L15 | Low |
| 1.11 | **Stale descriptions in `talkdsl-dsl.mdc`.** Its description says "develop to main Git workflow", but its body defers to `no-create-pr.mdc`. The rule body's Git section is already moved to `talkdsl-git-pr-workflow.mdc`. | `talkdsl-dsl.mdc` L2 | Low |
| 1.12 | **Legacy names are still valid.** `SmalltalkDynamicObject` and `SmalltalkMVUAppBase` in the analyzer's base-type check still exist in `CSharpDesktopEmitter.cs`. They are not stale; listed so nobody "cleans them up." | analyzer L693 | Info |

## 2. Path and glob problems in `talkdsl-appir-primitives.mdc`

| # | Finding |
|---|---|
| 2.1 | **Possible glob format problem.** `globs:` is written as a YAML list. Cursor documents `globs` as a comma-separated string, so the list form may not auto-attach. `talkdsl-flyout.mdc` has the same issue. |
| 2.2 | **Missing file:** `src/St2Native.Core/Emitters/SelectorMapper.cs`. It loads `talkdsl.interop.json` and defines `SelectorMappingRule`, which `CanonicalPrimitiveCatalog.FromInteropConfig` consumes. |
| 2.3 | `src/TalkDSL.Analyzers/**` also matches `bin/**` and `obj/**` build output (DLLs, caches). `src/TalkDSL.Analyzers/*.cs` plus `*.md` is enough. |
| 2.4 | All other listed paths exist: `AppIr/AppIrType.cs`, `AppIrPrimitiveContract.cs`, `Primitives/CanonicalPrimitiveCatalog.cs`, `PrimitiveContractValidator.cs`, `Analyzers/TalkDslAnalyzerRunner.cs`, the four emitters, both tests, and 5 `talkdsl.interop.json` files. `KotlinAndroidEmitter.cs` correctly isn't listed, because it reuses `KotlinEmitter` output. |
| 2.5 | **The Registration section is incomplete.** Interop rules can also set `qualifiedName` (an override), `isPure` (default **false**), `inputTypes` (default `String`), `outputType` (default `String`), `executionMode` (default `Sync`), and `errorKinds` (default `InvalidArgument`). See `CanonicalPrimitiveCatalog.BuildContractFromInteropRule`. |
| 2.6 | **Undocumented default.** `AppIrPrimitiveContract.Create` with no `errorKinds` falls back to `{None}`. That passes the validator's "non-empty ErrorKind" check, so the "closed subset" wording doesn't match the behavior. |

## 3. Overlap and context load in always-applied rules

There are **15 always-applied workspace rules**. `talkdsl-flyout.mdc` is always applied **and** has `globs`, so its globs are ignored. Two more rules load from the user level.

| Topic | Repeated in | Suggested owner |
|---|---|---|
| The reuse-layer checklist (host, then interpreter, catalog, hoister, emitter, `BundledResolvedGaps`, contract) | `maui-migration-generic-fixes`, `maui-migration-closeout` §3, `maui-look-and-feel` "Land it", `talkdsl-host-parity` checklist | `maui-migration-generic-fixes` |
| "Follow host reuse order" | `talkdsl-host-reuse`, `talkdsl-host-parity`, `talkdsl-host-chrome`, `maui-look-and-feel` | `talkdsl-host-reuse` |
| Flyout as Overlay with a light-dismiss shade | `talkdsl-flyout`, `talkdsl-host-chrome` §Flyout, `talkdsl-host-parity` (Flyout report), user-level `talkdsl-host-chrome` | `talkdsl-flyout` |
| "Don't invent hover/press colors" | `talkdsl-host-chrome`, `maui-look-and-feel`, user-level `talkdsl-host-chrome` | `talkdsl-host-chrome` |
| "Live must match MAUI" | `maui-look-and-feel`, `maui-migration-closeout` §2 | `maui-look-and-feel` |
| MVU purity (`update:model:` and `view:dispatch:`) | `talkdsl-core`, `talkdsl-dsl` | `talkdsl-core` |
| No reflection in Swift or Kotlin | `talkdsl-no-reflection-emit`, `talkdsl-standalone-swift` §No reflection, `talkdsl-core` | `talkdsl-no-reflection-emit` |
| Git and PR policy | `no-create-pr`, `talkdsl-dsl` §Git, `talkdsl-git-pr-workflow` | `no-create-pr` |
| Sibling-app tests location | `sibling-app-repositories`, `maui-migration-closeout` last paragraph | `sibling-app-repositories` |

These rules only matter for specific files but load on every turn: `android-deploy`, `talkdsl-standalone-swift`, `talkdsl-mvu-animation`, `talkdsl-host-chrome`, `talkdsl-flyout`, `maui-look-and-feel`, `maui-migration-closeout`, `maui-migration-generic-fixes`, `sibling-app-repositories`, `talkdsl-host-parity`.

Worth keeping always-on: `no-create-pr`, `talkdsl-core`, `talkdsl-dsl` (with the Git section trimmed), and `talkdsl-host-reuse` (short and used everywhere).

## 4. Proposed fixes, with file paths and replacement blocks

### 4.1 `.cursor/rules/talkdsl-appir-primitives.mdc`: replace the whole file

```markdown
---
description: Canonical AppIr primitive contract schema, catalog registration, validator/analyzer codes, and C#/Swift/Kotlin lowering.
globs: src/St2Native.Core/AppIr/**,src/St2Native.Core/Primitives/**,src/St2Native.Core/Analyzers/**,src/TalkDSL.Analyzers/*.cs,src/TalkDSL.Analyzers/*.md,src/St2Native.Core/Emitters/AppIrPrimitiveLoweringEmitter.cs,src/St2Native.Core/Emitters/SelectorMapper.cs,src/St2Native.Core/Emitters/CSharpEmitter.cs,src/St2Native.Core/Emitters/SwiftEmitter.cs,src/St2Native.Core/Emitters/KotlinEmitter.cs,tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs,tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs,**/talkdsl.interop.json
alwaysApply: false
---

# Canonical `AppIr` Primitive Contracts

## Schema (`src/St2Native.Core/AppIr/`)
- Use only `AppIrTypes`: `Unit`, `Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, closed `Record` / `Union`.
- Never leak platform types (`Task<T>`, `HttpResponseMessage`, `ReadOnlySpan<char>`, `URLSession`, `OkHttpClient`, `Exception` / `Throwable` / `NSError`). `AppIrTypeNormalizer` rejects them.
- Build contracts with `AppIrPrimitiveContract.Create(qualifiedName, receiverType, selector, isPure, executionMode, inputSchema, okType, errorKinds…)`. The output is always `Result<okType, errorKinds>`. Always pass explicit `errorKinds`; omitting them falls back to `{None}`.
- `errorKinds` is a closed subset of `AppIrErrorKind`. A new kind must be added in **four** places in one change: `AppIr/AppIrPrimitiveContract.cs`, and the emitted enums in `AppIrPrimitiveLoweringEmitter.EmitCSharp`, `EmitSwift` (`case camelCase`) and `EmitKotlin` (`UPPER_SNAKE`).
- `ExecutionMode` is `Sync` | `Async` | `EventStream`. Never model async with `Task<T>` in the schema.

## Registration
- Built-ins: `CanonicalPrimitiveCatalog.BuiltIn`, qualified name `io.talkdsl.<domain>.<Name>`.
- Interop: `talkdsl.interop.json` mappings (`SelectorMappingRule`, loaded by `SelectorMapper`) merge via `CanonicalPrimitiveCatalog.FromInteropConfig`. Default name `io.talkdsl.interop.<Receiver>.<Selector>` (`:` → `_`) unless `qualifiedName` is set. Defaults: `isPure` = **false**, `inputTypes`/`outputType` = `String`, `executionMode` = `Sync`, `errorKinds` = `InvalidArgument`.

## Diagnostics (two producers share TDSL001/TDSL002)
- `PrimitiveContractValidator` (pre-emit, Smalltalk line, reads `contract.IsPure` from the catalog): `TDSL_PRIM_CONTRACT`, `TDSL_PRIM_ARITY`, `TDSL_PRIM_TYPE`, `TDSL001` = unregistered primitive selector, `TDSL002` = impure primitive reachable from `view:dispatch:` / `render:` via `self` sends.
- `TalkDslGuardrailAnalyzer` (Roslyn, `#line`-mapped C#, reads attributes): `TDSL001` closed-world, `TDSL002` impure `[TalkDslPrimitive(IsPure = false)]` call reachable from `[TalkDslRender]` (transitive), `TDSL003` mutation and `TDSL004` nondeterminism **inside the `[TalkDslRender]` body only**.
- `[TalkDslPure]` / `[TalkDslUpdate]` only mark a method as lowered TalkDSL (subject to `TDSL001`); they do not enforce purity.
- Attribute simple names (`TalkDslRenderAttribute`, `TalkDslUpdateAttribute`, `TalkDslPureAttribute`, `TalkDslPrimitiveAttribute`; note `Dsl`, not `DSL`) are matched by ordinal string; do not rename them.

## Lowering (same change)
- `AppIrPrimitiveLoweringEmitter`: `MapCSharpType` → `AppIrResult<T>`, `MapSwiftType` → `Result<T, AppIrError>`, `MapKotlinType` → `AppIrResult<T>`. Wired through `CSharpEmitter`, `SwiftEmitter`, `KotlinEmitter` (`KotlinAndroidEmitter` reuses Kotlin output).
- Update `AppIrPrimitiveContractTests` and, when attributes or purity change, `TalkDslGuardrailAnalyzerTests`.
```

### 4.2 `.cursor/skills/talkdsl-new-primitive/SKILL.md`: replace steps 1 (errors bullet), 2 and 3

Replace:

```markdown
   - Errors: a subset of `AppIrErrorKind`. If a new kind is needed, add it to `AppIr/AppIrPrimitiveContract.cs` **and** to the emitted enum in `AppIrPrimitiveLoweringEmitter.EmitCSharp`.
2. **Register** it in `src/St2Native.Core/Primitives/CanonicalPrimitiveCatalog.cs` (`BuiltIn`), or through a `talkdsl.interop.json` rule for app interop.
3. **Analyzer metadata:** the emitted C# binding must carry `[TalkDslPrimitive(IsPure = <bool>)]` so both the Roslyn `TDSL002` and the `PrimitiveContractValidator` `TDSL002` see it.
```

with:

```markdown
   - Errors: an explicit, non-empty subset of `AppIrErrorKind`. A new kind goes in `src/St2Native.Core/AppIr/AppIrPrimitiveContract.cs` **and** the emitted enums in `AppIrPrimitiveLoweringEmitter.EmitCSharp`, `EmitSwift`, and `EmitKotlin`.
2. **Register** it in `src/St2Native.Core/Primitives/CanonicalPrimitiveCatalog.cs` (`BuiltIn`), or through a `talkdsl.interop.json` mapping (set `isPure` explicitly; it defaults to `false`).
3. **Purity metadata (two sources, keep them equal):**
   - The catalog contract's `IsPure` drives `PrimitiveContractValidator` `TDSL002`.
   - The emitted C# binding's `[TalkDslPrimitive(IsPure = <bool>)]` drives Roslyn `TDSL002`.
```

### 4.3 `.cursor/rules/talkdsl-core.mdc`: replace the first Purity bullet

Replace:

```markdown
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`).
```

with:

```markdown
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`). Enforcement: `TDSL002` is transitive; `TDSL003`/`TDSL004` check only the render body, so keep helpers pure by hand.
```

### 4.4 `handoff-cursor-architecture.md`: replace line 15

Replace:

```markdown
- [x] Create `.cursor/rules/talkdsl-appir-primitives.mdc` scoped to `**/AppIr/**` and `**/Primitives/**` enforcing canonical primitive schemas and Native AOT safety.
```

with:

```markdown
- [x] Create `.cursor/rules/talkdsl-appir-primitives.mdc` scoped to AppIr, Primitives, Analyzers, `TalkDSL.Analyzers`, the AppIr lowering emitter + C#/Swift/Kotlin emitters, `SelectorMapper.cs`, their tests, and `**/talkdsl.interop.json`, enforcing canonical primitive schemas and Native AOT safety.
```

And replace line 7's diagnostics clause:

```markdown
via Roslyn `IOperation` analyzers (`TDSL001`–`TDSL004`) plus the pre-emit `PrimitiveContractValidator` (`TDSL_PRIM_*`),
```

with:

```markdown
via Roslyn `IOperation` analyzers (`TDSL001`–`TDSL004`) plus the pre-emit `PrimitiveContractValidator` (`TDSL_PRIM_*`, and its own `TDSL001` unregistered-selector / `TDSL002` impure-in-render),
```

### 4.5 `.cursor/rules/talkdsl-flyout.mdc`: replace the frontmatter

```markdown
---
description: TalkDSL Flyout host chrome is Overlay-only (never Inline push). Lock host/emitter Flyout behavior and MVU Flyout DSL conventions.
globs: **/*.st,**/MainWindow.axaml.cs,**/CSharpDesktopEmitter.cs,**/TalkDSLDesktopRuntime.cs,**/SwiftEmitter.cs,**/KotlinAndroidEmitter.cs,**/talkdsl.interop.json
alwaysApply: false
---
```

### 4.6 `.cursor/rules/talkdsl-host-chrome.mdc`: replace the `## Flyout` section with a pointer

```markdown
## Flyout
- See `talkdsl-flyout.mdc` (Overlay-only, host owns the slide).
```

Frontmatter:

```markdown
---
description: TalkDSL Live/desktop host chrome — declared colors only, no Fluent hover/focus recolors or Nesting() styles that break MVU.
globs: src/SmalltalkBrowser/**,src/St2Native.Core/Emitters/CSharpDesktopEmitter.cs,**/TalkDSLDesktopRuntime.cs
alwaysApply: false
---
```

### 4.7 `.cursor/rules/talkdsl-dsl.mdc`: fix the description and shrink the Git section

Frontmatter description:

```markdown
description: TalkDSL MVU DSL conventions (update/view boundaries, match:, immutable updates, cascades, interpreter/emitter parity).
```

Replace the whole `## Git` section with:

```markdown
## Git
- See `no-create-pr.mdc` and `talkdsl-git-pr-workflow.mdc`.
```

### 4.8 Make file-specific always-applied rules glob-scoped (frontmatter only; bodies unchanged)

`.cursor/rules/android-deploy.mdc`

```markdown
---
description: When Android installDebug fails, rebuild the emitter and regenerate Kotlin. Do not patch Generated sources.
globs: src/St2Native.Core/Emitters/Kotlin*.cs,src/St2Native.Core/Emitters/WidgetPropSelectors.cs,**/Generated/**/KotlinAndroid/**,tests/St2Native.Core.Tests/AndroidDeployEmissionTests.cs
alwaysApply: false
---
```

`.cursor/rules/talkdsl-standalone-swift.mdc`

```markdown
---
description: Standalone Swift/SwiftUI emit — MVU, ViewModel, UDF; multi-file; no reflection; .st remains source of truth.
globs: src/St2Native.Core/Emitters/Standalone*.cs,src/St2Native.Core/Emitters/Swift*.cs,**/Generated/**/Swift/**
alwaysApply: false
---
```

`.cursor/rules/talkdsl-mvu-animation.mdc`

```markdown
---
description: TalkDSL widget animations — finish chrome pulse before MVU rebuild; animateOnTap labels have no gray hover; TextField taps use handled pointer events.
globs: **/*.st,src/SmalltalkBrowser/**,src/St2Native.Core/Emitters/CSharpDesktopEmitter.cs,src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs,src/St2Native.Core/Emitters/SwiftEmitter.cs
alwaysApply: false
---
```

`.cursor/rules/maui-look-and-feel.mdc`, `.cursor/rules/maui-migration-closeout.mdc`, `.cursor/rules/maui-migration-generic-fixes.mdc`: keep each existing `description:` and use this in all three:

```markdown
globs: src/St2Native.Core/Migration/Maui/**,MauiSamples/**,**/*-TalkDSL/**,tests/St2Native.Core.Tests/MauiBehaviorRemigrateContractTests.cs
alwaysApply: false
```

`.cursor/rules/talkdsl-host-parity.mdc` (keep the existing description):

```markdown
globs: src/SmalltalkBrowser/MainWindow.axaml.cs,src/St2Native.Core/Emitters/**,src/St2Native.Core/Migration/Maui/HostParityReport.cs,src/St2Native.Core/Migration/Maui/MauiBehaviorRemigrateContracts.cs,tests/St2Native.Core.Tests/HostParityReportTests.cs
alwaysApply: false
```

`.cursor/rules/sibling-app-repositories.mdc` (keep the existing description):

```markdown
globs: tests/**,**/*-TalkDSL/Tests/**
alwaysApply: false
```

### 4.9 `.cursor/rules/maui-migration-closeout.mdc`: replace §3's numbered list with a pointer

```markdown
## 3. Lock anything the next app can reuse

Hand-tuning one `Shared/*.st` is not the lock. Land the reusable layers listed in `maui-migration-generic-fixes.mdc` in the same change.

App-only data (a forecast list, a fake quit) stays in that app's `.st` and gap file. Do not copy it into `BundledResolvedGaps`.
```

Also delete the final paragraph ("Tests of the ported app go in …"); `sibling-app-repositories.mdc` owns that.

### 4.10 `.cursor/rules/talkdsl-standalone-swift.mdc`: replace `## No reflection`

```markdown
## No reflection

- See `talkdsl-no-reflection-emit.mdc`.
```

### 4.11 User-level duplicates (outside the repo)

Preferred: delete `~/.cursor/rules/talkdsl-host-chrome.mdc` and `~/.cursor/rules/talkdsl-mvu-animation.mdc`, because the workspace copies are newer and more complete. If you keep them, replace each `description:` line.

```markdown
description: Apply when working on TalkDSL / Avalonia Live hosts — Overlay flyouts, declared colors only, no Fluent Nesting() styles. Workspace .cursor/rules/talkdsl-host-chrome.mdc takes precedence.
```

```markdown
description: Apply when working on TalkDSL widget animation or MVU Live host — finish pulse before dispatch; no gray hover on animateOnTap labels. Workspace .cursor/rules/talkdsl-mvu-animation.mdc takes precedence.
```

### 4.12 Optional code-side changes (would need `dotnet test` afterwards)

- **`src/TalkDSL.Analyzers/TalkDslGuardrailAnalyzer.cs`**: tighten `IsTrustedRuntimeType` so `AppIr*` and `Program` are only trusted when the type isn't a `.st` class. For example, require `!IsUserLoweredTalkDslMethod`-style base-type checks first, or move `PricingEngineExports`, `DotNetVault`, `LocalSyncQueue`, and `Program` behind a check for the generated file path.
- **`src/St2Native.Core/Primitives/PrimitiveContractValidator.cs`**: rename the validator-side codes to `TDSL_PRIM_UNREGISTERED` and `TDSL_PRIM_IMPURE_RENDER` so they stop sharing IDs with Roslyn. Update `AppIrPrimitiveContractTests` L149–150 and the rule's Diagnostics section to match.
