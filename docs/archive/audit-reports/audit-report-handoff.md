# TalkDSL guardrail audit: rules, handoff docs, skill, compiler, analyzer and AppIr

No repository files were modified. `CLAUDE.md` and `AGENTS.md` do not exist in the repo. The handoff files inspected were `handoff-cursor-architecture.md`, `handoff2.md` and `.cursor/HANDOFF.md`.

---

## 1. Collisions and stale names

### 1.1 SmallSharp

| Location | Finding |
|---|---|
| `~/.cursor/rules/talkdsl-host-chrome.mdc` (user-level) | Its description says "TalkDSL / **SmallSharp** / Avalonia Live hosts". |
| `~/.cursor/rules/talkdsl-mvu-animation.mdc` (user-level) | Its description says "TalkDSL / **SmallSharp** widget animation". |
| Repo source, rules, docs, tests | No occurrences. The only repo hit is the audit prompt inside `audit-talkdsl-handoff.sh`. |

Both user-level files also duplicate repo rules with the same names, and those repo rules are `alwaysApply: true`. The user-level `talkdsl-mvu-animation.mdc` is already stale: its `Kinds:` list is missing `#slideInFromRight` and `#slideInFromLeft`, and it lacks the NavigationPage push/pop line.

### 1.2 `.talk` versus `.st`

There are no `*.talk` files in the workspace. The parser, workspace and samples all use `.st`. The `.talk` name appears in these places:
- `.cursor/rules/talkdsl-core.mdc:20`: "After modifying any `.talk` file…" This trigger never fires for real `.st` edits.
- `handoff-cursor-architecture.md:7` and `:32`: "mapping diagnostics back to `.talk` source spans".
- `setup-talkdsl-handoff.sh:13`, `:38` and `:64` would write the stale text again if the script is re-run.
- `tests/.../TalkDslGuardrailAnalyzerTests.cs` uses `Counter.talk` and `GuardedCounter.talk` as fixture names. This is harmless, but it keeps the wrong extension alive.

### 1.3 MVU selector and type names in the rules do not match the code

| Rule / handoff text | Actual code |
|---|---|
| `render:` | `view:dispatch:` (`SampleApp/Shared/App.st`). `CSharpEmitter.ResolveMethodMarkerAttribute` accepts both `render:` and `view:dispatch:`. |
| `update:` "action handlers" | `update:model:` (the emitter also accepts the legacy `update:`). |
| `Action` dispatch | `Msg` / `#symbol` messages (`talkdsl-dsl.mdc` and `talkdsl-standalone-swift.mdc` already say `Msg`). |

`talkdsl-core.mdc` and `handoff-cursor-architecture.md` describe `render:`, `update:` and `Action`, while `talkdsl-dsl.mdc` in the same always-on set says `view:dispatch:`, `update:model:` and `Msg`.

### 1.4 TDSL diagnostic IDs

| ID | Roslyn analyzer (`src/TalkDSL.Analyzers/TalkDslDiagnostics.cs`) | Pre-emit validator (`src/St2Native.Core/Primitives/PrimitiveContractValidator.cs`) |
|---|---|---|
| `TDSL001` | Closed-world violation | Same ID, but here it means "Unregistered closed-world primitive selector" (line 165). |
| `TDSL002` | Render purity (`[TalkDslRender]`) | Same ID for transitive impure primitive use from `render:` or `view:dispatch:` (line 249). |
| `TDSL003`, `TDSL004` | Mutation and determinism | Not used. |
| `TDSL_PRIM_CONTRACT`, `TDSL_PRIM_ARITY`, `TDSL_PRIM_TYPE` | Not in `AnalyzerReleases.*.md` | Validator only. |

- The IDs line up with `AnalyzerReleases.Shipped.md` and the handoff, so there is no numeric mismatch.
- However, two different engines emit `TDSL001` and `TDSL002` with different messages and locations: Smalltalk line from the validator, `#line`-mapped C# from the analyzer. The `TDSL_PRIM_*` codes are not documented in any rule or skill.
- The skill says "add … an analyzer purity test (`TDSL002`)", but it does not say whether that means the validator or the Roslyn analyzer. `AppIrPrimitiveContractTests` asserts the validator `TDSL002`; `TalkDslGuardrailAnalyzerTests` asserts the Roslyn one.

### 1.5 Attribute names

- **Consistent:** `[TalkDslRender]`, `[TalkDslUpdate]`, `[TalkDslPure]` and `[TalkDslPrimitive(IsPure = …)]` match everywhere: the handoff, the skill, `TalkDslGuardrailAnalyzer` (`*AttributeName` constants), `AppIrPrimitiveLoweringEmitter.EmitCSharp` (lines 78–90) and `CSharpEmitter.ResolveMethodMarkerAttribute` (lines 394–400).
- **Casing drift:** the attributes are `TalkDsl*`, but runtime types are `TalkDSL*` (`TalkDSLRuntime`, `TalkDSLMVUApp`, `TalkDSLObject`). This is intentional enough to leave alone, because the analyzer matches on the exact string `AttributeClass.Name`. Renaming would break detection.
- **Simple-name matching:** `HasAttribute` and `TryGetPrimitivePurity` compare only the simple name, not the namespace. Any foreign `TalkDslPrimitiveAttribute` would be trusted.

### 1.6 Namespace and assembly collision

- `src/TalkDSL.Analyzers/*.cs` (assembly **TalkDSL.Analyzers**) declares `namespace St2Native.Core.Analyzers;`.
- `src/St2Native.Core/Analyzers/TalkDslAnalyzerRunner.cs` (assembly **St2Native.Core**) declares the same namespace.
- One namespace is split across two assemblies, and the project name does not match its namespace.

### 1.7 Legacy `Smalltalk*` runtime names

- `CSharpDesktopEmitter.cs:256` and `:263` emit `SmalltalkDynamicObject : DynamicObject` and `SmalltalkMVUAppBase`. `TalkDslGuardrailAnalyzer.IsUserLoweredTalkDslMethod` still lists both as lowered-TalkDSL bases.
- `DynamicObject` is `System.Dynamic`. That conflicts with `talkdsl-core.mdc`'s "zero `dynamic`" unless that rule is scoped to `CSharpEmitter` (Native AOT) and not the desktop/Live emitter. The rule does not say so.
- `handoff2.md` cites `SmalltalkClrRuntime` and `SmalltalkMVUApp`. The current emitters use `TalkDSLRuntime` and `TalkDSLMVUApp`.

### 1.8 Other stale or misleading names

- `src/St2Native.Core/Emitters/StandaloneMvuAnalyzer.cs` is not a Roslyn analyzer, but the "Analyzer" suffix collides with the `TDSL` analyzer vocabulary. This is informational only.
- `AppIrErrorKind` is declared in `AppIr/AppIrPrimitiveContract.cs` and again as emitted text in `AppIrPrimitiveLoweringEmitter.EmitCSharp` (lines 92+). Nothing ties the two lists together, so the enum values can drift.
- **Rule and skill versus code on errors:**
  - `talkdsl-appir-primitives.mdc` and the skill say each primitive has "a closed `ErrorKind` enum".
  - In the code, every contract carries a **subset** of the single shared `AppIrErrorKind` (`AppIrResultType(OkType, ErrorKinds)`).
  - The lowered result types are:

    | Target | Lowered result type |
    |---|---|
    | C# | `AppIrResult<T>` |
    | Swift | `Result<T, AppIrError>` |
    | Kotlin | `AppIrResult<T>` |

- **Missing type in rule and skill:** `AppIrTypes.Unit` / `AppIrTypeKind.Unit` exists in code but is not listed in the rule or the skill. The skill also omits `Map<String, T>`.
- **Missing registration step:** the skill never mentions `CanonicalPrimitiveCatalog`, which is where contracts are actually registered. It also never mentions that interop selectors become `io.talkdsl.interop.{Receiver}.{Selector}` (`CanonicalPrimitiveCatalog.cs:120–121`).
- **Git workflow conflicts:**
  - `talkdsl-dsl.mdc` says "Promote a stable `develop` batch with a pull request into `main`".
  - `handoff2.md` §5 says "open a PR from `develop` into `main`".
  - Both conflict with the always-on `no-create-pr.mdc`.
- `handoff2.md` has an unchecked checklist even though `NativeEmissionMode.cs` and `EmissionModeHelpers.cs` already exist, so the file is stale.

---

## 2. Path and glob mismatches in `talkdsl-appir-primitives.mdc`

Current globs: `["**/AppIr/**", "**/Primitives/**", "**/Emitters/**"]`

| Glob | Matches | Problem |
|---|---|---|
| `**/AppIr/**` | `src/St2Native.Core/AppIr/AppIrType.cs`, `AppIrPrimitiveContract.cs` | Correct. |
| `**/Primitives/**` | `src/St2Native.Core/Primitives/CanonicalPrimitiveCatalog.cs`, `PrimitiveContractValidator.cs` | Correct. |
| `**/Emitters/**` | All 24 files in `src/St2Native.Core/Emitters/` | **Too broad.** Only 4 touch primitives: `AppIrPrimitiveLoweringEmitter.cs`, `CSharpEmitter.cs`, `SwiftEmitter.cs` and `KotlinEmitter.cs`. The rule currently attaches to `KotlinAndroidEmitter`, `SwiftIosEmitter`, the `Standalone*` files, `SelectorMapper` and others. |
| *(missing)* | `src/TalkDSL.Analyzers/**` | The rule says "update … analyzer metadata in the same change", but the analyzer project is not matched. `**/Analyzers/**` would only match `St2Native.Core/Analyzers/`. |
| *(missing)* | `src/St2Native.Core/Analyzers/**` | `TalkDslAnalyzerRunner.cs` is not matched. |
| *(missing)* | `tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs`, `TalkDslGuardrailAnalyzerTests.cs` | The test edits the skill requires never pick up the rule. |
| *(missing)* | `**/talkdsl.interop.json` | Interop rules feed `CanonicalPrimitiveCatalog` and generate contracts. |

**Body mismatches:**
- The rule omits `Unit`.
- It describes a per-primitive closed `ErrorKind` enum where the code uses a subset of the shared `AppIrErrorKind`.
- It does not name the registration point (`CanonicalPrimitiveCatalog`), the validator codes (`TDSL_PRIM_*`), or the lowering emitter.

---

## 3. Rule overlaps and context bloat in `alwaysApply` rules

**15 repo rules are `alwaysApply: true`:**
- `no-create-pr`
- `maui-migration-generic-fixes`
- `android-deploy`
- `talkdsl-host-parity`
- `maui-migration-closeout`
- `talkdsl-standalone-swift`
- `talkdsl-flyout`
- `talkdsl-core`
- `talkdsl-host-reuse`
- `talkdsl-no-reflection-emit`
- `talkdsl-host-chrome`
- `talkdsl-dsl`
- `talkdsl-mvu-animation`
- `sibling-app-repositories`
- `maui-look-and-feel`

Together they inject roughly 6–7k tokens into every turn, including pure compiler and AppIr work. In addition, `talkdsl-git-pr-workflow.mdc` has `globs: ["**/*"]` with `alwaysApply: false`, so it auto-attaches on **every** file read. It attached in this session when the handoff was read.

| Overlap | Rules involved | Note |
|---|---|---|
| Flyout Overlay-only / no Inline | `talkdsl-flyout`, `talkdsl-host-chrome` §Flyout, `.cursor/HANDOFF.md`, user `~/.cursor/rules/talkdsl-host-chrome.mdc` | `talkdsl-flyout` is `alwaysApply: true` **and** has globs, so the globs are ignored. |
| Host-control reuse order | `talkdsl-host-reuse`, restated in `talkdsl-host-parity`, `talkdsl-host-chrome`, `maui-look-and-feel`, `maui-migration-generic-fixes` | The same 3-step rule appears five times. |
| Remigrate layer list (host → interpreter → catalog → hoister → emitter → BundledResolvedGaps → contract) | `maui-migration-generic-fixes` (7 steps), `maui-migration-closeout` §3 (5 steps), `talkdsl-host-parity` items 2–5, `maui-look-and-feel` "Land it" | Three near-identical checklists. |
| No reflection in emitted code | `talkdsl-core` §Purity, `talkdsl-no-reflection-emit`, `talkdsl-standalone-swift` §No reflection | `talkdsl-core` already points to the other two. |
| No invented hover/press/focus fills | `talkdsl-host-chrome` §Colors, `maui-look-and-feel` §Do not, `.cursor/HANDOFF.md` | Duplicate. |
| Animation / TextField tunnel tap | Repo `talkdsl-mvu-animation`, user `talkdsl-mvu-animation` (stale), `.cursor/HANDOFF.md`, `talkdsl-host-chrome` | Duplicate, and the user copy is older. |
| Git / PR flow | `no-create-pr`, `talkdsl-dsl` §Git pipeline, `talkdsl-git-pr-workflow` (`**/*`), `handoff2.md` §5 | **Contradiction:** `talkdsl-dsl` tells the agent to promote via PR, while `no-create-pr` forbids it. |
| Domain-specific rules that are always on | `android-deploy`, `talkdsl-standalone-swift`, `sibling-app-repositories`, the three `maui-*` rules, `talkdsl-flyout`, `talkdsl-mvu-animation`, `talkdsl-host-chrome` | Each is relevant only to its own file set and should be glob-scoped. |

---

## 4. Proposed fixes (exact paths and replacement blocks)

### 4.1 `.cursor/rules/talkdsl-appir-primitives.mdc`: replace the whole file

```markdown
---
description: Canonical AppIr primitive contract schema, catalog registration, validator/analyzer codes, and C#/Swift/Kotlin lowering.
globs:
  - "src/St2Native.Core/AppIr/**"
  - "src/St2Native.Core/Primitives/**"
  - "src/St2Native.Core/Analyzers/**"
  - "src/TalkDSL.Analyzers/**"
  - "src/St2Native.Core/Emitters/AppIrPrimitiveLoweringEmitter.cs"
  - "src/St2Native.Core/Emitters/CSharpEmitter.cs"
  - "src/St2Native.Core/Emitters/SwiftEmitter.cs"
  - "src/St2Native.Core/Emitters/KotlinEmitter.cs"
  - "tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs"
  - "tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs"
  - "**/talkdsl.interop.json"
alwaysApply: false
---

# Canonical `AppIr` Primitive Contracts

## Schema (`src/St2Native.Core/AppIr/`)
- Use only `AppIrTypes`: `Unit`, `Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, closed `Record` / `Union`.
- Never leak platform types (`Task<T>`, `HttpResponseMessage`, `ReadOnlySpan<char>`, `URLSession`, `OkHttpClient`, `Exception`/`Throwable`/`NSError`). `AppIrTypeNormalizer` rejects them.
- Build contracts with `AppIrPrimitiveContract.Create(qualifiedName, receiverType, selector, isPure, executionMode, inputSchema, okType, errorKinds…)`. Output is always `Result<okType, ErrorKinds>`; `ErrorKinds` is a closed subset of the shared `AppIrErrorKind` enum (add a value there, and in the emitted copy in `AppIrPrimitiveLoweringEmitter.EmitCSharp`, if none fits).
- `ExecutionMode` is `Sync` | `Async` | `EventStream`; never model async with `Task<T>` in the schema.

## Registration
- Built-ins: `CanonicalPrimitiveCatalog.BuiltIn` (qualified name `io.talkdsl.<domain>.<Name>`).
- Interop rules in `talkdsl.interop.json` become `io.talkdsl.interop.<Receiver>.<Selector>`.

## Diagnostics
- Pre-emit validator (`PrimitiveContractValidator`, Smalltalk line): `TDSL_PRIM_CONTRACT`, `TDSL_PRIM_ARITY`, `TDSL_PRIM_TYPE`, plus `TDSL001` (unregistered selector) and `TDSL002` (impure primitive reachable from `view:dispatch:` / `render:`).
- Roslyn analyzer (`TalkDslGuardrailAnalyzer`, `#line`-mapped C#): `TDSL001`–`TDSL004`, keyed on `[TalkDslRender]`, `[TalkDslUpdate]`, `[TalkDslPure]`, `[TalkDslPrimitive(IsPure = …)]`. Attribute simple names are matched by string; do not rename.

## Lowering (same change)
- `AppIrPrimitiveLoweringEmitter`: `MapCSharpType` → `AppIrResult<T>`, `MapSwiftType` → `Result<T, AppIrError>`, `MapKotlinType` → `AppIrResult<T>`; wire through `CSharpEmitter`, `SwiftEmitter`, `KotlinEmitter`.
- Update `AppIrPrimitiveContractTests` and, when attributes/purity change, `TalkDslGuardrailAnalyzerTests`.
```

### 4.2 `.cursor/rules/talkdsl-core.mdc`: replace the body below the front matter

```markdown
# TalkDSL Core Guardrails

## Language & Architecture Boundaries
- TalkDSL `.st` uses a bounded Smalltalk-like syntax (keyword messages and `;` cascades). Never introduce Objective-C bracket syntax, C headers, or Smalltalk reflection (`perform:`, `doesNotUnderstand:`, `become:`).
- Keep TalkDSL thin: declarative widget trees in `view:dispatch:` (legacy `render:`), model dictionaries, `Msg` symbols, and pure state logic in `update:model:` (legacy `update:`).
- Isolate I/O, HTTP, persistence, OS APIs, and heavy compute behind typed AppIr **primitives** (see `talkdsl-appir-primitives.mdc`).

## Purity & Native AOT Rules
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`).
- Side-effecting primitives run only from `update:model:` and return results as typed completion messages.
- `CSharpEmitter` (Native AOT) output: zero `System.Reflection`, `dynamic`, `Activator.CreateInstance`, reflection-based JSON. `CSharpDesktopEmitter` (Live/desktop) is not Native AOT and still uses `SmalltalkDynamicObject`.
- Kotlin/Swift: see `talkdsl-no-reflection-emit.mdc`.

## Mandatory Verification Loop
- After modifying any `.st` file, compiler pass, emitter, `AppIr`/`Primitives`, or `src/TalkDSL.Analyzers`, run `dotnet test` and fix any `TDSL001`–`TDSL004` / `TDSL_PRIM_*` diagnostics before completing the task.
```

### 4.3 `.cursor/skills/talkdsl-new-primitive/SKILL.md`: replace the body below the front matter

```markdown
# Add a Canonical TalkDSL Primitive

1. **Define the contract** with `AppIrPrimitiveContract.Create(...)`:
   - Qualified name `io.talkdsl.<domain>.<Name>`; receiver type + selector as written in `.st`.
   - `IsPure` (`true` = deterministic transform, `false` = I/O/OS) and `ExecutionMode` (`Sync` | `Async` | `EventStream`).
   - Inputs/outputs with `AppIrTypes` only (`Unit`, `Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, closed records/unions).
   - Errors: a subset of `AppIrErrorKind`. If a new kind is needed, add it to `AppIr/AppIrPrimitiveContract.cs` **and** the emitted enum in `AppIrPrimitiveLoweringEmitter.EmitCSharp`.
2. **Register** it in `src/St2Native.Core/Primitives/CanonicalPrimitiveCatalog.cs` (`BuiltIn`), or via a `talkdsl.interop.json` rule for app interop.
3. **Analyzer metadata:** the emitted C# binding must carry `[TalkDslPrimitive(IsPure = <bool>)]` so the Roslyn `TDSL002` and `PrimitiveContractValidator` `TDSL002` both see it.
4. **Lower all targets** in `AppIrPrimitiveLoweringEmitter`:
   - C#: static binding returning `AppIrResult<T>` (`Task<AppIrResult<T>>` for `Async`); no reflection/`dynamic`.
   - Swift: `Result<T, AppIrError>`, `async` for `Async`.
   - Kotlin: `AppIrResult<T>` sealed class, `suspend` for `Async`.
5. **Verify:**
   - `tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs`: contract, arity/type (`TDSL_PRIM_*`), validator purity (`TDSL002`), lowering per target.
   - `tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs`: Roslyn `TDSL002` when the primitive is called from `[TalkDslRender]`.
   - Run `dotnet test`.
```

### 4.4 `handoff-cursor-architecture.md`

Replace line 7:

```markdown
- **Closed-World & Purity Enforcement:** Enforce compile-time closed-world dispatch and `view:dispatch:` / `render:` purity via Roslyn `IOperation` analyzers (`TDSL001`–`TDSL004`) plus the pre-emit `PrimitiveContractValidator` (`TDSL_PRIM_*`), mapping diagnostics back to `.st` source spans via `#line`.
```

Replace line 32:

```markdown
- [x] Verify `#line` directives / source map spans map all `TDSL001`–`TDSL004` diagnostics directly back to the exact `.st` file, line, and column.
```

Make the same `.talk` → `.st` edits in the heredocs at `setup-talkdsl-handoff.sh` lines 13, 38 and 64. Otherwise re-running the script writes the stale text again.

### 4.5 `.cursor/rules/talkdsl-dsl.mdc`: replace the `## Git pipeline` section

```markdown
## Git
- Work directly on `develop`; no `feat/*` branches. PR policy: see `no-create-pr.mdc` (currently: no PRs).
```

### 4.6 `.cursor/rules/talkdsl-git-pr-workflow.mdc`: replace the front matter

```markdown
---
description: Git branch flow (develop -> main) and pre-promotion checks. Apply only when the user explicitly asks to promote develop to main.
alwaysApply: false
---
```

### 4.7 `handoff2.md`

- In §4.B, replace `SmalltalkClrRuntime` with `TalkDSLRuntime`.
- Replace `SmalltalkMVUApp` with `TalkDSLMVUApp`. It appears 2 times.
- Replace the last checklist line with:

```markdown
- [ ] Commit tested changes to `develop`. Do not open a PR unless the user explicitly asks (see `no-create-pr.mdc`).
```

- Either tick the items that `NativeEmissionMode.cs` and `EmissionModeHelpers.cs` already satisfy, or mark the file as superseded at the top.

### 4.8 `.cursor/rules/talkdsl-host-chrome.mdc`: replace the `## Flyout` and `## Reuse host controls` sections

```markdown
## Flyout
- See `talkdsl-flyout.mdc` (Overlay-only, host slides the pane).
```

Leave the reuse order only in `talkdsl-host-reuse.mdc`.

### 4.9 Glob-scope the domain-specific always-on rules

Set `alwaysApply: false` and add globs:

| File | New front matter `globs` |
|---|---|
| `.cursor/rules/android-deploy.mdc` | `["**/KotlinAndroid/**", "src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs", "src/St2Native.Core/Emitters/KotlinEmitter.cs", "tests/St2Native.Core.Tests/AndroidDeployEmissionTests.cs"]` |
| `.cursor/rules/talkdsl-standalone-swift.mdc` | `["src/St2Native.Core/Emitters/*Swift*.cs", "**/Generated/**/Swift/**"]` |
| `.cursor/rules/talkdsl-flyout.mdc` | Keep its existing globs. Change only `alwaysApply: true` → `false`, and drop the broad `"**/*.cs"`. |
| `.cursor/rules/talkdsl-mvu-animation.mdc`, `.cursor/rules/talkdsl-host-chrome.mdc` | `["src/SmalltalkBrowser/**", "src/St2Native.Core/Emitters/CSharpDesktopEmitter.cs", "**/Shared/*.st", "**/Anim.st"]` |
| `.cursor/rules/maui-migration-generic-fixes.mdc`, `.cursor/rules/maui-migration-closeout.mdc`, `.cursor/rules/maui-look-and-feel.mdc` | `["src/St2Native.Core/Migration/Maui/**", "**/*-TalkDSL/**", "**/MigrationGaps/**", "tests/St2Native.Core.Tests/Maui*.cs"]` |
| `.cursor/rules/sibling-app-repositories.mdc` | `["tests/**", "**/*-TalkDSL/Tests/**"]` |

Keep these always-on: `talkdsl-core`, `talkdsl-dsl`, `talkdsl-no-reflection-emit`, `talkdsl-host-reuse`, `talkdsl-host-parity` and `no-create-pr`. That cuts always-on context to about 40% of today.

Optional: shorten the layer checklists in `maui-migration-closeout` §3 and `maui-look-and-feel` §"Land it" to "Land the reusable layers in `maui-migration-generic-fixes.mdc`".

### 4.10 User-level duplicates (outside the repo)

- Delete `~/.cursor/rules/talkdsl-host-chrome.mdc` and `~/.cursor/rules/talkdsl-mvu-animation.mdc`. The repo versions supersede them.
- If you keep them for other workspaces, change the description in each to:

```markdown
description: Apply when working on TalkDSL Live/Avalonia hosts — <rest unchanged>
```

  Also copy the repo `Kinds:` line into the animation file:

```markdown
Kinds: `#scalePulse` `#scaleTo` `#fadePulse` `#slideUp` `#slideDown` `#slideInFromRight` `#slideInFromLeft`. New kinds need a host change, not only `.st`.
```

### 4.11 Analyzer namespace collision (code change)

1. In `src/TalkDSL.Analyzers/TalkDslDiagnostics.cs` and `src/TalkDSL.Analyzers/TalkDslGuardrailAnalyzer.cs`:

```csharp
namespace TalkDSL.Analyzers;
```

2. In `src/St2Native.Core/Analyzers/TalkDslAnalyzerRunner.cs`, add below the existing usings:

```csharp
using TalkDSL.Analyzers;
```

3. Add `using TalkDSL.Analyzers;` to `tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs` and `AppIrPrimitiveContractTests.cs` if they reference `TalkDslDiagnostics` or `TalkDslGuardrailAnalyzer`.
4. Run `dotnet test`.

### 4.12 Optional follow-ups (not required for the rule fixes)

- **Separate the validator from the analyzer:**
  - Prefix validator diagnostics `TDSL001` and `TDSL002` in `PrimitiveContractValidator.cs` as `TDSL_PRIM_CLOSED` and `TDSL_PRIM_PURITY`, so they no longer share IDs with Roslyn.
  - Alternatively, keep the shared IDs and document the dual source, which 4.1 already does.
  - If you rename them, update the assertions at `AppIrPrimitiveContractTests.cs:149–150`.
- **Stop `AppIrErrorKind` drift:** generate the emitted C# `AppIrErrorKind` in `AppIrPrimitiveLoweringEmitter.EmitCSharp` from `Enum.GetValues<AppIrErrorKind>()` instead of a hard-coded copy.
- **Rename the desktop runtime types:** rename `SmalltalkDynamicObject` and `SmalltalkMVUAppBase` in `CSharpDesktopEmitter.cs` to `TalkDSLDesktopObject` and `TalkDSLDesktopMVUApp`. Update `TalkDslGuardrailAnalyzer.IsUserLoweredTalkDslMethod` at the same time.
- **Rename the fixtures:** change `Counter.talk` and `GuardedCounter.talk` in `TalkDslGuardrailAnalyzerTests.cs` to `.st`.
