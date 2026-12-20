# Audit: `handoff-xamarin-migrator.md` (reviewed as a plan that hasn't run yet)

**Overall:** No stale names were found. `SmallSharp` doesn't appear anywhere, and the `TDSL001`–`TDSL004` / `TDSL_PRIM_*` IDs and `TalkDsl*Attribute` names in the rules match the source. Every path and type the handoff relies on exists. The real problems are:

- the gap-file format the handoff describes doesn't match the code;
- one Migration Gaps button label actually belongs to a different tab;
- the deploy step doesn't match `DeviceDiscovery` / `DeployTargetOs`;
- there's no planned project reference for the dashboard tests;
- two rule globs would load the wrong rules into Xamarin work.

## 1. Collisions or stale names

### Verified as present and correct

| Item the handoff relies on | Status |
|---|---|
| `src/St2Native.Core/Migration/Maui/`, `MauiMigrator.Migrate(string, string, bool)`, `MauiProjectScanner`, `MauiResolvedGapStore`, `MauiMigrationModels.cs`, `TalkDSLMvuEmitter.cs`, `MauiBehaviorRemigrateContracts.cs` | Present |
| `migrate-maui` dispatch in `src/St2Native.Cli/Program.cs` (top-level `if (args[0] == "migrate-maui")`, line 6) | Present |
| `Microsoft.CodeAnalysis.CSharp` 5.0.0 in `St2Native.Core.csproj` | Present |
| `NativeEmissionModeTests.TempProject` (`private sealed class`, line 530), `MauiBehaviorRemigrateContractTests` | Present. `TempProject` is private, so copy the pattern rather than reference it |
| `TalkDSL.sln`, `src/SmalltalkBrowser/Deploy/{DeviceDiscovery,DeployTargetOs,NativeDeployer}.cs` | Present |
| `CommunityToolkit.Mvvm` 8.3.2 and `Avalonia.AvaloniaEdit` 11.4.0 in `SmalltalkBrowser.csproj` | Present |
| `MainWindow.axaml.cs` "about 11,000 lines" | Accurate (10,985) |
| SmalltalkBrowser UI: "Import MAUI...", "Project Extraction Manifest", "Extracted …" `avaloniaEdit:TextEditor` tabs, "Migration Gaps", "Show resolved", "Copy agent prompt", "Transcript & Trace" | Present in `MainWindow.axaml` |
| `TDSL001`–`TDSL004` (`TalkDslDiagnostics.cs`), `TDSL_PRIM_CONTRACT/ARITY/TYPE/UNREGISTERED/PURITY` (`PrimitiveContractValidator.cs`) | Match `talkdsl-core.mdc`, `talkdsl-appir-primitives.mdc` and `SKILL.md` |
| `TalkDslRenderAttribute`, `TalkDslUpdateAttribute`, `TalkDslPureAttribute`, `TalkDslPrimitiveAttribute` (`Dsl` casing), `TrustedRuntimeClassNames` | Match the analyzer constants and the emitted attribute classes |
| `AppIrTypes`, `AppIrTypeNormalizer`, `AppIrErrorKind`, `AppIrExecutionMode`, `AppIrPrimitiveContract.Create`, `CanonicalPrimitiveCatalog.BuiltIn` / `FromInteropConfig` / `DefaultInteropQualifiedName`, `QualifiedNamePattern`, `MapCSharpType` / `MapSwiftType` / `MapKotlinType`, `RegisteredContracts`, `TalkDSLPrimitives` → `AppPrimitives` (both Standalone brands) | Present. The handoff doesn't touch any of these, and the rules and skill agree with each other |
| No-reflection rules apply only to TalkDSL emitters | Consistent: the `talkdsl-core.mdc` C# bullet names `CSharpEmitter` only |

### Mismatches between the handoff and the code

| # | Handoff text | What the code does | Impact |
|---|---|---|---|
| 1a | Gap files use "the same format as the MAUI gap files (`Status: Open`, …)" | `MauiGapSuggestionBuilder.FormatGapMarkdown` writes **no** Status line for open gaps. `Status:` only appears as `- **Status:** Resolved …`. The format also contains `## Suggested Smalltalk` and `## Host / emitter notes`, which don't apply to C#→C#. The string "Status: Open" appears nowhere in the repo except this handoff. | "Same format" can't be satisfied and can't be verified |
| 1b | Step 1 names `MauiResolvedGapStore` as the gap-format source | The writer is `MauiGapSuggestionBuilder.WriteGapFiles` / `FormatGapMarkdown`. `WriteGapFiles` merges `MauiResolvedGapStore.LoadCatalog()`, which reads the bundled catalog plus `~/.talkdsl/maui-resolved-gaps`. | Reusing it would mix MAUI→TalkDSL resolved gaps into Xamarin output |
| 1c | Migration Gaps screen: "Copy what to fix" reused from the "Migration Gaps" tab | "Copy what to fix" is on the **Host Parity** tab (`CopyHostParityFixCommand`). The Migration Gaps tab has "Copy Smalltalk", "Copy agent prompt", "Open gap file" and "Show resolved". | Wrong reuse source |
| 1d | "a gap-list view and its view model" given as an example of a **movable** piece | No standalone gap view model exists. The gap logic (`MigrationGapItem`, `LoadMigrationGaps`, `ShowResolvedMigrationGaps`) lives inside `SystemBrowserViewModel.cs` (1,744 lines), and the view is inline in `MainWindow.axaml` (lines 773–823). | The example presumes the answer that Step 1 item 5 is supposed to work out |
| 1e | Build & Deploy for "Android, iOS, Mac Catalyst, Windows" on "device/simulator" | `DeployTargetOs` = `Android, iOS, Mac, Windows` (no Mac Catalyst). `DeviceDiscovery` lists **physical iOS devices only** ("v1: physical devices only"), and Mac/Windows return the id `"local"`. | The simulator path doesn't exist, and the OS→TFM mapping is unspecified |
| 1f | "`dotnet build -t:Run -f <tfm>` with the device id" | No device-selection MSBuild property or TFM version is named. The repo builds `net11.0`, and Core pins `Microsoft.Maui.Graphics` 9.0.82. | The Step 4 test "deploy command line is …" isn't concrete |
| 1g | `tests/St2Native.Core.Tests/MigrationDashboard*Tests.cs` testing dashboard view models | `St2Native.Core.Tests.csproj` references only `St2Native.Core`. `MigrationDashboard` would be an Avalonia `WinExe`. | Won't compile without an added `ProjectReference`, and the handoff doesn't plan one |
| 1h | Test 1 "differs only in `using` lines" vs the "Known renamed APIs" row (`Device.BeginInvokeOnMainThread` → `MainThread…`) | If the fixture's ViewModel calls `Device.*`, both requirements can't hold at once | Contradiction inside the handoff |
| 1i | "keep [custom renderers], register via `AddCompatibilityRenderer`" and test 3 "no `Xamarin.Forms` references" | Renderer files also need the `Xamarin.Forms.Platform.*` → `Microsoft.Maui.Controls.Compatibility.Platform.*` rename, the compatibility package, and `UseMauiCompatibility()`. The handoff doesn't specify these, and the availability of the compat API depends on the pinned MAUI version. | Not verifiable as written |
| 1j | Done: "the dashboard … migrate[s] the fixture for both layouts" | The fixture only exists in a test temp directory, so there is nothing on disk for a manual dashboard or CLI run | Not verifiable |

## 2. Path and glob mismatches

### `.cursor/rules/talkdsl-appir-primitives.mdc`

Every glob target exists:

- `AppIr/{AppIrPrimitiveContract,AppIrType}.cs`
- `Primitives/{CanonicalPrimitiveCatalog,PrimitiveContractValidator}.cs`
- `Analyzers/TalkDslAnalyzerRunner.cs`
- `TalkDSL.Analyzers/{*.cs,AnalyzerReleases.*.md,*.csproj}`
- all 8 named emitters
- `Workspace/SmalltalkWorkspace.cs`
- the two test files
- 5× `talkdsl.interop.json`

None of these globs overlap the handoff's new paths, and I found no stale entries. One gap: the body mentions `KotlinAndroidEmitter`, but the globs don't include it. That's harmless, because the body says it reuses the Kotlin output.

### Paths the handoff creates, checked against existing rule globs

| New path | Glob that matches it | Problem |
|---|---|---|
| `<outputDir>/<AppName>.Maui/MigrationGaps/*.md` | `maui-migration.mdc`: `**/MigrationGaps/**` | **Collision.** It loads the MAUI→TalkDSL close-out rule ("replace placeholders in `Shared/*.st`", `BundledResolvedGaps`, `TalkDSLMvuEmitter`, remigrate contracts) into Xamarin→MAUI work. That contradicts the handoff's "does not go through TalkDSL". |
| `src/MigrationDashboard/MainWindow.axaml.cs` (Avalonia's default name) | `talkdsl-flyout.mdc`: `**/MainWindow.axaml.cs` | **Collision.** The Flyout host-chrome rule would load for the dashboard. |
| `tests/St2Native.Core.Tests/XamarinMigrator*Tests.cs`, `MigrationDashboard*Tests.cs` | `sibling-app-repositories.mdc`: `tests/**` | It says "Do not add app-specific tests under `tests/St2Native.Core.Tests`". The synthetic fixture tests the tool, not an app, so this is fine, but the handoff should say so. |
| Step 1 reads `src/SmalltalkBrowser/MainWindow.axaml.cs` | `talkdsl-host-parity`, `talkdsl-host-reuse`, `talkdsl-host-chrome`, `talkdsl-mvu-animation`, `talkdsl-flyout` | 5 Live-host rules load and none apply to the dashboard. This is context bloat, not a conflict. |
| Proposed `.cursor/rules/xamarin-migration.mdc` globs | — | Leaves out `src/TalkDSL.Dashboard.Shared/**` and `tests/St2Native.Core.Tests/MigrationDashboard*.cs` |
| Step 1 item 6 | — | Only checks the "no-reflection rules' globs". It should also check `maui-migration.mdc` (`**/MigrationGaps/**`, `**/*-TalkDSL/**`) and `talkdsl-flyout.mdc` (`**/MainWindow.axaml.cs`). |
| `src/St2Native.Core/Migration/Xamarin/**`, `src/MigrationDashboard/**` vs `src/St2Native.Core/Emitters/**`, `**/Generated/**`, `**/Generated/**/Swift/**`, `**/Generated/**/KotlinAndroid/**` | none | OK, as long as `<outputDir>` contains no `Generated` segment (the handoff already requires that) |

## 3. Overlaps and context bloat in `alwaysApply` rules

Only two rules are `alwaysApply: true`: `talkdsl-core.mdc` (about 25 lines) and `no-create-pr.mdc` (6 lines). Both are lean.

| Overlap | Where | Note |
|---|---|---|
| How TDSL002–004 are enforced (transitive vs. render body only) | `talkdsl-core.mdc` Purity bullet and `talkdsl-appir-primitives.mdc` Diagnostics | Same fact stated twice. It's in sync today but could drift. |
| PR policy | `talkdsl-core.mdc` Git bullet → `no-create-pr.mdc`, and the handoff's "Branch & Safety" section | Only pointers, low cost |
| Scope | `talkdsl-core.mdc` has no scope statement | The Purity/AOT section loads for every Xamarin task. It's correctly limited to `CSharpEmitter`, but nothing says that tools whose output doesn't come from `.st` are exempt. The handoff has to argue this itself. |
| Verification loop | `talkdsl-core.mdc` lists `.st`, compiler, emitter, `AppIr` / `Primitives`, `TalkDSL.Analyzers` | It doesn't cover `Migration/**`. The handoff's Step 3 runs the full `dotnet test` anyway, so there's no gap in practice. |

## 4. Proposed fixes (I haven't applied any of these)

### 4.1 `handoff-xamarin-migrator.md`: the Gaps bullet under Design

Replace:

```markdown
- **Gaps:** anything not converted automatically gets a `MigrationGaps/<Name>.md` in the output, using the same
  format as the MAUI gap files (`Status: Open`, source file and line, what to do). Do not invent replacement APIs.
```

with:

```markdown
- **Gaps:** anything not converted automatically gets a `MigrationGaps/<Name>.md` in the output. Write them with a new
  `XamarinGapWriter` in `Migration/Xamarin/` (do **not** call `MauiGapSuggestionBuilder.WriteGapFiles` or
  `MauiResolvedGapStore.LoadCatalog` / `PublishToCatalog`; they merge the MAUI→TalkDSL resolved catalog). Format:
  `# Migration gap — <Subject>`, `- **Category:** \`<Category>\``, `- **Source:** \`<file>:<line>\``,
  `- **Status:** Open`, `- **Message:** …`, `## What to do`, `## Agent prompt (paste into Cursor)`.
  No `## Suggested Smalltalk`. Resolved detection must stay compatible with `MauiResolvedGapStore.IsResolvedMarkdown`.
  Do not invent replacement APIs.
```

### 4.2 `handoff-xamarin-migrator.md`: the Migration Gaps and Build & Deploy rows of the screens table

Replace:

```markdown
| Migration Gaps | List of `MigrationGaps/*.md` with Show resolved, Open gap file, Copy what to fix, Copy agent prompt | "Migration Gaps" tab |
| Build & Deploy | `dotnet build` the output per platform, then run on a chosen device/simulator (Android, iOS, Mac Catalyst, Windows) | `Deploy/DeviceDiscovery.cs`, `Deploy/DeployTargetOs.cs`, Deploy toolbar |
```

with:

```markdown
| Migration Gaps | List of `MigrationGaps/*.md` with Show resolved, Open gap file, Copy "What to do", Copy agent prompt | "Migration Gaps" tab (`MainWindow.axaml` lines ~773–823; logic in `SystemBrowserViewModel.LoadMigrationGaps` / `MigrationGapItem`). Drop "Copy Smalltalk" |
| Build & Deploy | `dotnet build` the output per platform, then run on a device from `DeviceDiscovery.ListDevices` (Android devices/emulators via adb, physical iOS devices only, Mac Catalyst and Windows as `local`) | `Deploy/DeviceDiscovery.cs`, `Deploy/DeployTargetOs.cs` (`Mac` maps to the `-maccatalyst` TFM), Deploy toolbar |
```

### 4.3 `handoff-xamarin-migrator.md`: the reuse rules (movable example and deploy command)

Replace:

```markdown
  can move **without behavior change** to `SmalltalkBrowser` (for example `DeviceDiscovery`, `DeployTargetOs`, a gap-list view
  and its view model). `SmalltalkBrowser` then references the shared library.
```

with:

```markdown
  can move **without behavior change** to `SmalltalkBrowser` (candidates: `DeviceDiscovery`, `DeployTargetOs` /
  `DeployDevice` / `DeployTargetOsExtensions`, which have no Avalonia dependency). The gap list lives inside
  `SystemBrowserViewModel` and `MainWindow.axaml`; classify it in Step 1, do not presume it is movable.
  `SmalltalkBrowser` then references the shared library.
```

Then replace:

```markdown
- MAUI deploy uses `dotnet build -t:Run -f <tfm>` with the device id from `DeviceDiscovery`; do not reuse `NativeDeployer`'s
  Swift/Kotlin paths.
```

with:

```markdown
- MAUI deploy uses `dotnet build -t:Run -f <tfm>` with the device id from `DeviceDiscovery`; do not reuse `NativeDeployer`'s
  Swift/Kotlin paths. Pin the mapping in one `MauiDeployCommand` class and confirm each property against the pinned MAUI SDK in Step 1:
  Android `-f net<V>-android -p:AdbTarget="-s <serial>"`; iOS `-f net<V>-ios -p:RuntimeIdentifier=ios-arm64 -p:_DeviceName=<udid>`;
  `Mac` `-f net<V>-maccatalyst` (no device id); Windows `-f net<V>-windows10.0.19041.0` (no device id).
  `<V>` = `XamarinMigrationOptions.TargetDotNetVersion` (default `11.0`, matching the repo SDK).
```

### 4.4 `handoff-xamarin-migrator.md`: the Options bullet

Replace:

```markdown
- **Options:** `XamarinProjectLayout Layout` = `SingleProject` | `MultiProject`; `bool UseCompatibilityRenderers` (default `true`).
```

with:

```markdown
- **Options:** `XamarinProjectLayout Layout` = `SingleProject` | `MultiProject`; `bool UseCompatibilityRenderers` (default `true`);
  `string TargetDotNetVersion` (default `"11.0"`, used for every `net<V>-<platform>` TFM).
```

### 4.5 `handoff-xamarin-migrator.md`: the custom renderers row

Replace:

```markdown
| Custom renderers / effects | With `UseCompatibilityRenderers`: keep them, register via `ConfigureMauiHandlers(h => h.AddCompatibilityRenderer(...))` and add a gap "port to handler". Without it: gap only |
```

with:

```markdown
| Custom renderers / effects | With `UseCompatibilityRenderers`: keep them, rename `Xamarin.Forms.Platform.<OS>` → `Microsoft.Maui.Controls.Compatibility.Platform.<OS>`, add `.UseMauiCompatibility()` and register via `ConfigureMauiHandlers(...)` using the compat API available in the pinned MAUI version (confirm in Step 1), and add a gap "port to handler". Without it: gap only |
```

### 4.6 `handoff-xamarin-migrator.md`: Step 1 item 6 and the new rule's globs

Replace:

```markdown
6. Confirm the no-reflection rules' globs do not cover `src/St2Native.Core/Migration/Xamarin/**`, `src/MigrationDashboard/**`, or the output folder.
```

with:

```markdown
6. Confirm no rule glob in `.cursor/rules/*.mdc` other than `xamarin-migration.mdc` covers `src/St2Native.Core/Migration/Xamarin/**`,
   `src/MigrationDashboard/**`, `src/TalkDSL.Dashboard.Shared/**`, or the output folder. Known hits today:
   `maui-migration.mdc` `**/MigrationGaps/**` (output gap files) and `talkdsl-flyout.mdc` `**/MainWindow.axaml.cs`
   (name the dashboard window `MigrationDashboardWindow.axaml(.cs)`). Ignore the Live-host rules loaded by reading
   `src/SmalltalkBrowser/MainWindow.axaml.cs`; they do not apply to the dashboard.
7. Pin the MAUI workload/package version and confirm the compat-renderer API and deploy properties from item 4.3.
```

Then replace:

```markdown
- Add a glob-scoped rule `.cursor/rules/xamarin-migration.mdc` (globs: `src/St2Native.Core/Migration/Xamarin/**`,
  `src/MigrationDashboard/**`, `tests/St2Native.Core.Tests/XamarinMigrator*.cs`) stating this policy and the minimal-change goal.
```

with:

```markdown
- Add a glob-scoped rule `.cursor/rules/xamarin-migration.mdc` (globs: `src/St2Native.Core/Migration/Xamarin/**`,
  `src/MigrationDashboard/**`, `src/TalkDSL.Dashboard.Shared/**`, `tests/St2Native.Core.Tests/XamarinMigrator*.cs`,
  `tests/St2Native.Core.Tests/MigrationDashboard*.cs`) stating this policy, the minimal-change goal, and that
  `maui-migration.mdc` (MAUI→TalkDSL close-out) does not apply to Xamarin output `MigrationGaps/`.
```

### 4.7 `handoff-xamarin-migrator.md`: the Step 2 fixture and test 1

Replace:

```markdown
Build a small synthetic Xamarin.Forms fixture in a temp directory (shared project + Android and iOS heads, one page with
```

with:

```markdown
Build a small synthetic Xamarin.Forms fixture via a reusable `XamarinFixture.WriteTo(string dir)` test helper (tool test, not an
app test, so `sibling-app-repositories.mdc` does not apply) in a temp directory (shared project + Android and iOS heads, one page with
```

Then replace:

```markdown
1. `ViewModels_are_unchanged_except_usings`: diff of every ViewModel/model/service file differs only in `using` lines.
```

with:

```markdown
1. `ViewModels_are_unchanged_except_usings`: diff of every ViewModel/model/service file differs only in `using` lines
   (the fixture ViewModel must not call `Device.*`; renamed APIs are covered by a separate `Known_renamed_apis_are_rewritten` test on code-behind).
```

### 4.8 `handoff-xamarin-migrator.md`: the Step 4 test project reference and Done criteria

Replace:

```markdown
- Tests (`tests/St2Native.Core.Tests/MigrationDashboard*Tests.cs`, view models only, headless): migrating the fixture fills the
```

with:

```markdown
- Put the dashboard view models in a non-UI class library `src/MigrationDashboard.ViewModels/` (net11.0, `CommunityToolkit.Mvvm`,
  references `St2Native.Core`), add it to `TalkDSL.sln`, and add a `ProjectReference` to it from `St2Native.Core.Tests.csproj`.
- Tests (`tests/St2Native.Core.Tests/MigrationDashboard*Tests.cs`, view models only, headless): migrating the fixture fills the
```

Then replace:

```markdown
- `st2native migrate-xamarin` and the dashboard both migrate the fixture for both layouts.
```

with:

```markdown
- `st2native migrate-xamarin` and the dashboard view model both migrate the fixture (written by `XamarinFixture.WriteTo`) for both layouts,
  asserted by `XamarinMigrator_cli_both_layouts` and `MigrationDashboard_migrates_both_layouts` tests.
```

### 4.9 `.cursor/rules/talkdsl-flyout.mdc`: narrow the frontmatter glob

Replace:

```text
globs: **/*.st,**/MainWindow.axaml.cs,**/CSharpDesktopEmitter.cs,**/TalkDSLDesktopRuntime.cs,**/SwiftEmitter.cs,**/KotlinAndroidEmitter.cs,**/talkdsl.interop.json
```

with:

```text
globs: **/*.st,src/SmalltalkBrowser/MainWindow.axaml.cs,**/CSharpDesktopEmitter.cs,**/TalkDSLDesktopRuntime.cs,**/SwiftEmitter.cs,**/KotlinAndroidEmitter.cs,**/talkdsl.interop.json
```

### 4.10 `.cursor/rules/maui-migration.mdc`: exclude Xamarin output

Add right after the `# MAUI migration` heading:

```markdown
Scope: MAUI→TalkDSL output only (`*-TalkDSL/`, `Shared/*.st`). XamarinMigrator output (`*.Maui/MigrationGaps/`) is C#/XAML and follows `xamarin-migration.mdc`; ignore this rule there.
```

### 4.11 `.cursor/rules/talkdsl-core.mdc`: add a scope line and remove the duplicated enforcement detail

Replace:

```markdown
# TalkDSL Core Guardrails

## Language & Architecture Boundaries
```

with:

```markdown
# TalkDSL Core Guardrails

Scope: `.st` sources, the TalkDSL compiler/interpreter, AppIr, analyzers, and emitters. Tools whose output is not emitted from `.st` (e.g. XamarinMigrator's MAUI output) follow their own glob-scoped rule.

## Language & Architecture Boundaries
```

Then replace:

```markdown
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`). Enforcement: `TDSL002` is transitive; `TDSL003` / `TDSL004` check only the render body, so keep helpers pure by hand.
```

with:

```markdown
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`). Only `TDSL002` is transitive; keep helpers pure by hand (details: `talkdsl-appir-primitives.mdc`).
```
