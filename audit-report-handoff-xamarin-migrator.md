# Audit: `handoff-xamarin-migrator.md` compared with the current code, rules and skills

**Summary.** The migrator, CLI, dashboard and tests all exist and cover every step in the handoff. There are no stale TalkDSL names: no `SmallSharp`, and the `TDSL` diagnostic IDs and attribute names are consistent. The drift is in the handoff itself. It still describes a `.sln`, a `CSharpSyntaxRewriter`, an XML-DOM XAML rewrite, and a `TalkDSL.Dashboard.Shared` library. The code and `xamarin-migration.mdc` have moved past all four. The handoff has no `- [x]` checkboxes, so I treated Steps 1–4 and the Done Criteria as the checked-off tasks. Shell commands were blocked, so I could not run `dotnet test` or `git diff`; everything below comes from reading files.

---

## 1. Collisions and stale names

### TalkDSL names: no drift

| Item | Rule / skill says | Code | Status |
|---|---|---|---|
| `SmallSharp` | — | Not found anywhere in `src/` | OK |
| Roslyn IDs | `TDSL001`–`TDSL004` | `TalkDslDiagnostics.cs`: `ClosedWorldId`, `RenderPurityId`, `NoExternalMutationId`, `RenderDeterminismId` | OK |
| Validator IDs | `TDSL_PRIM_CONTRACT/ARITY/TYPE/UNREGISTERED/PURITY` | `PrimitiveContractValidator.cs`, all five present | OK |
| Attribute names | `TalkDslRender/Update/Pure/PrimitiveAttribute` (`Dsl`, not `DSL`) | Analyzer constants (lines 22–25) match the emitted classes in `AppIrPrimitiveLoweringEmitter.cs` (lines 78–87) | OK |
| `TrustedRuntimeClassNames`, `AppIrTypeNormalizer`, `QualifiedNamePattern`, `DefaultInteropQualifiedName`, `FromInteropConfig` | Named in the rule and skill | All exist where the rule says. `FromInteropConfig` is called from the workspace and the C#, Swift and Kotlin emitters | OK |
| `AppIrErrorKind`, kept in four places | Rule and skill | Defined in `AppIr/AppIrPrimitiveContract.cs` and in the emitter's C#, Swift and Kotlin enums | OK |
| `AppIrPrimitiveContract.Create(...)` parameter order and `{None}` fallback | Rule | Matches | OK |

### Handoff statements that no longer match the code

| # | Handoff line | Code now |
|---|---|---|
| H1 | Line 76: "`.sln` updated". Line 113: "`.sln` entries" | `XamarinMigrator` writes `<AppName>.slnx` (`SolutionPath`, `WriteSolution`), and the tests check `.slnx` |
| H2 | Line 39: "rewrite C# with Roslyn `CSharpSyntaxRewriter`" | `XamarinCSharpRewriter` parses with Roslyn and applies `TextChange` spans. It does not use `CSharpSyntaxRewriter` |
| H3 | Line 40: "XAML with `System.Xml.Linq` (`LoadOptions.PreserveWhitespace`)" | `XamarinXamlRewriter` uses plain ordinal text replacements and a regex scan, with no XML DOM |
| H4 | Line 33: `Migrate(string, string, XamarinMigrationOptions options)` | `XamarinMigrationOptions? options = null` (the default is `SingleProject`) |
| H5 | Line 81: "`[assembly: Dependency]` → `AddSingleton` in `MauiProgram.cs`" | The attributes are kept. Registrations go into `MauiProgram.cs` only for the single-project layout. For the multi-project layout they go into each head's `CreateMauiApp(builder => …)` (Android `MainApplication`, iOS `AppDelegate`). The gap file is `Modernize_DependencyService` |
| H6 | Line 85 lists only `Device.*` and `MessagingCenter` as obsolete. Line 88 lists `Frame`/`ListView` as "out of scope (gap only)" | `Modernize_ObsoleteApis` also lists `ListView`, `TableView`, the `*Cell` types, `Frame`, `*AndExpand`, non-`Async` `DisplayAlert`/animations, `Application.MainPage` and `[XamlCompilation]`. A gap is also written for the Xamarin Community Toolkit xmlns (`Xaml_*`) |
| H7 | Line 80: "`clr-namespace` / `assembly` references renamed to match the new projects" | Only `Xamarin.Forms.Core` and `Xamarin.Forms.Xaml` are renamed. App project and assembly names are kept, so app `clr-namespace` references need no rename |
| H8 | Line 116, test 8: "skipped when the MAUI workload is missing" | `[XamarinBuildFact]` is opt-in through `TALKDSL_XAMARIN_BUILD=1` and builds Android only (both layouts) |
| H9 | Lines 61–64 and 121–122: move code into `src/TalkDSL.Dashboard.Shared/`, and change `SmalltalkBrowser` to reference it | That folder does not exist. `xamarin-migration.mdc` now says to link UI-free files with `<Compile Include … Link>` and not to change SmalltalkBrowser. `MigrationDashboard.ViewModels.csproj` links `Deploy/DeployTargetOs.cs` and `Deploy/DeviceDiscovery.cs`. The handoff and the rule contradict each other |
| H10 | Line 48: the dashboard "referencing `St2Native.Core`" | `MigrationDashboard.csproj` references only `MigrationDashboard.ViewModels`, which references `St2Native.Core`. Line 123 already describes this split |
| H11 | Lines 21–22: the rule globs are 3 entries | `xamarin-migration.mdc` has 6. It adds `src/MigrationDashboard.ViewModels/**`, `tests/…/XamarinFixture.cs` and `tests/…/MigrationDashboard*.cs` |
| H12 | Line 56: "command lines from `MauiDeployCommand`", shown as if it already existed | `MauiDeployCommand` is new code in `src/MigrationDashboard.ViewModels/` |
| H13 | Not mentioned in the handoff | `MIGRATION_REPORT.md` is written, and the migrator refuses to write into an existing output folder it did not create. Worth adding to the summary |

Handoff names that do match the code: `MauiProjectScanner`, `MauiResolvedGapStore.IsResolvedMarkdown` and `LoadCatalog`, `MauiGapSuggestionBuilder`, `MauiMigrationModels.cs`, `TalkDSLMvuEmitter`, `NativeDeployer`, `DeviceDiscovery`, `DeployTargetOs`, `SystemBrowserViewModel.LoadMigrationGaps`, `NativeEmissionModeTests.TempProject` and `MauiBehaviorRemigrateContractTests`. `MainWindow.axaml.cs` is about 10,986 lines ("about 11,000" is correct). All six dashboard tabs exist, `migrate-xamarin` and `--layout single|multi` are in the CLI, and every named test exists. `TempProject` is declared in both `NativeEmissionModeTests` and `AndroidDeployEmissionTests`, but both are private nested classes, so the duplicate name is harmless.

---

## 2. Path and glob mismatches

### `talkdsl-appir-primitives.mdc`

| Glob | Matches | Status |
|---|---|---|
| `src/St2Native.Core/AppIr/**` | `AppIrPrimitiveContract.cs`, `AppIrType.cs` | OK |
| `src/St2Native.Core/Primitives/**` | `CanonicalPrimitiveCatalog.cs`, `PrimitiveContractValidator.cs` | OK |
| `src/St2Native.Core/Analyzers/**` | `TalkDslAnalyzerRunner.cs` | OK |
| `src/TalkDSL.Analyzers/*.cs`, `*.md`, `*.csproj` | Analyzer, diagnostics, `AnalyzerReleases.*.md`, csproj (`bin/` and `obj/` are excluded) | OK |
| The 8 named `Emitters/*.cs` files and `Workspace/SmalltalkWorkspace.cs` | All exist | OK |
| The two named test files | Both exist | OK |
| `**/talkdsl.interop.json` | 5 files (`SampleApp`, 4 under `MauiSamples`) | OK |
| **Missing:** `src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs` | The rule body says `KotlinAndroidEmitter` reuses the Kotlin primitive output, but the globs leave it out | Minor gap |

### Paths named in the handoff

- Missing: `src/TalkDSL.Dashboard.Shared/`. This is H9 and is intentional under the current rule, so the handoff should stop requiring it.
- The handoff's test glob `tests/St2Native.Core.Tests/XamarinMigrator*.cs` does not match `XamarinFixture.cs`. The rule already fixes this (H11).
- Step 1 item 6 still holds: `talkdsl-no-reflection-emit.mdc` (`src/St2Native.Core/Emitters/**`, `**/Generated/**`) does not cover the `Migration/Xamarin` folder, the `MigrationDashboard*` folders or `<out>/<App>.Maui/`. The tests also assert that no `Generated` folder is written.
- `talkdsl-flyout.mdc` (`**/MainWindow.axaml.cs`) is avoided as intended by `MigrationDashboardWindow`.

### Rules from other areas that load on Xamarin work

| Rule | Glob | Effect |
|---|---|---|
| `maui-migration.mdc` | `**/MigrationGaps/**` | Matches the Xamarin output's `*.Maui/MigrationGaps/`. It loads an 80-line MAUI→TalkDSL rule whose first paragraph says to ignore it there. `**/*-TalkDSL/**` already covers the real MAUI→TalkDSL gap folders |
| `sibling-app-repositories.mdc` | `tests/**` | Loads on `XamarinMigratorTests.cs` with the instruction "do not add app-specific tests here". The Xamarin fixture is synthetic, so this is noise rather than a violation |
| `talkdsl-host-reuse`, `talkdsl-host-chrome`, `talkdsl-mvu-animation` | `src/SmalltalkBrowser/**` | Load if anyone edits the linked `Deploy/*.cs` files. Low impact |

---

## 3. Overlaps and context bloat in the always-applied rules

Two rules are always applied: `talkdsl-core.mdc` and `no-create-pr.mdc`.

| # | Overlap | Recommendation |
|---|---|---|
| A1 | The `talkdsl-core.mdc` Git bullet "PR policy: see `no-create-pr.mdc`" points to a rule that is already always loaded | Keep only "work on `develop`, no `feat/*`" |
| A2 | The `talkdsl-core.mdc` scope sentence names the Xamarin migrator. That exception is already stated in `xamarin-migration.mdc` (Output policy) and in the scope note of `maui-migration.mdc` | Make the scope generic ("tools whose output is not emitted from `.st` follow their own glob rule") and drop the tool name |
| A3 | The `TDSL002`/`TDSL003`/`TDSL004` enforcement details in `talkdsl-core.mdc` duplicate the Diagnostics section of `talkdsl-appir-primitives.mdc` | Keep the purity principle in core and point to the primitives rule for which diagnostic checks what |
| A4 | The `CSharpDesktopEmitter … SmalltalkDynamicObject` detail is about one emitter but sits in an always-loaded rule | Acceptable, since it prevents a real misread. Optionally move it to a desktop-emitter glob rule |
| A5 | The `talkdsl-core.mdc` verification loop lists `src/TalkDSL.Analyzers` but not `src/St2Native.Core/Analyzers/` (`TalkDslAnalyzerRunner`), which the primitives rule covers | Add the missing path |
| A6 | `talkdsl-git-pr-workflow.mdc` restates the no-PR policy | Not always applied; no change needed |

---

## 4. Proposed fixes

No files were changed. Apply these if you want the handoff and rules to match the code.

### 4.1 `handoff-xamarin-migrator.md`: rule globs (lines 21–22)

Replace:
```markdown
- Add a glob-scoped rule `.cursor/rules/xamarin-migration.mdc` (globs: `src/St2Native.Core/Migration/Xamarin/**`,
  `src/MigrationDashboard/**`, `tests/St2Native.Core.Tests/XamarinMigrator*.cs`) stating this policy and the minimal-change goal.
```
with:
```markdown
- Add a glob-scoped rule `.cursor/rules/xamarin-migration.mdc` (globs: `src/St2Native.Core/Migration/Xamarin/**`,
  `src/MigrationDashboard/**`, `src/MigrationDashboard.ViewModels/**`, `tests/St2Native.Core.Tests/XamarinMigrator*.cs`,
  `tests/St2Native.Core.Tests/XamarinFixture.cs`, `tests/St2Native.Core.Tests/MigrationDashboard*.cs`) stating this policy and the minimal-change goal.
```

### 4.2 Entry point and rewrite technique (lines 33–34 and 39–41)

Replace:
```markdown
  next to `Migration/Maui/`. Entry point: `XamarinMigrator.Migrate(string xamarinSolutionDir, string outputDir, XamarinMigrationOptions options)`
  returning a `XamarinMigrationResult` (files written, gaps written, warnings).
```
with:
```markdown
  next to `Migration/Maui/`. Entry point: `XamarinMigrator.Migrate(string xamarinSolutionDir, string outputDir, XamarinMigrationOptions? options = null)`
  returning a `XamarinMigrationResult` (files, gaps, gap files, warnings, `MIGRATION_REPORT.md` path). The output folder must be outside the
  source, and an existing `<AppName>.Maui/` is replaced only if it contains `MIGRATION_REPORT.md`.
```
Replace:
```markdown
- **Minimal diffs:** rewrite C# with Roslyn `CSharpSyntaxRewriter` (preserve trivia: comments, blank lines,
  indentation) and XAML with `System.Xml.Linq` (`LoadOptions.PreserveWhitespace`). Only touch nodes that must change.
  A file with nothing to change is copied byte-for-byte.
```
with:
```markdown
- **Minimal diffs:** parse C# with Roslyn and apply `TextChange` spans only where MAUI requires an edit (comments, blank lines,
  indentation untouched); rewrite XAML with ordinal text replacements (xmlns, `Xamarin.Forms.Core` / `.Xaml` assembly names) so
  attribute order and whitespace stay exact. A file with nothing to change is copied byte-for-byte (BOM preserved).
```

### 4.3 Conversion table (lines 76, 80, 81 and 85)

Replace the `Layout MultiProject` row's ending `.sln` updated |` with:
```markdown
mirroring the Xamarin solution structure; `<AppName>.slnx` lists the library and heads |
```
Replace the XAML row with:
```markdown
| XAML | Default `xmlns` → `http://schemas.microsoft.com/dotnet/2021/maui`; `clr-namespace:Xamarin.Forms` and `assembly=Xamarin.Forms.Core` / `.Xaml` → MAUI equivalents. App assembly names are unchanged, so app `clr-namespace` references are kept. `RelativeLayout` and the Xamarin Community Toolkit xmlns → `Xaml_*` gap |
```
Replace the `DependencyService` row with:
```markdown
| `DependencyService` | `[assembly: Dependency(typeof(X))]` kept, and the type is also registered with `AddSingleton<IX, X>()`: in `MauiProgram.cs` (`#if ANDROID` / `#if IOS`) for the single layout, or in each head's `CreateMauiApp(builder => …)` (Android `MainApplication`, iOS `AppDelegate`) for the multi layout. `DependencyService.Get<IX>()` call sites are left working and listed in `Modernize_DependencyService` |
```
Replace the `Known renamed APIs` row with:
```markdown
| Known renamed APIs | `Color.<Name>` → `Colors.<Name>`. APIs that still compile but are obsolete (`Device.*`, `MessagingCenter`, `ListView` / `TableView` / `*Cell`, `Frame`, `*AndExpand`, non-`Async` `DisplayAlert` / animations, `Application.MainPage`, `[XamlCompilation]`) are left unchanged and listed in `Modernize_ObsoleteApis`; removed members (`Color.Default`, `Color.Accent`, `Application.Properties`) → `Api_*` gap |
```

### 4.4 Dashboard reuse (lines 48 and 61–64)

Replace:
```markdown
A separate Avalonia desktop app, `src/MigrationDashboard/` (added to `TalkDSL.sln`), referencing `St2Native.Core`.
```
with:
```markdown
A separate Avalonia desktop app, `src/MigrationDashboard/` (added to `TalkDSL.sln`), referencing the UI-free
`src/MigrationDashboard.ViewModels/` (which references `St2Native.Core`).
```
Replace:
```markdown
- Move reusable, non-Smalltalk code into a shared library `src/TalkDSL.Dashboard.Shared/` (Avalonia class library) only when it
  can move **without behavior change** to `SmalltalkBrowser` (for example `DeviceDiscovery`, `DeployTargetOs`, a gap-list view
  and its view model). `SmalltalkBrowser` then references the shared library.
```
with:
```markdown
- Reuse UI-free `SmalltalkBrowser` files only by `<Compile Include="..\SmalltalkBrowser\…" Link="…" />` in
  `MigrationDashboard.ViewModels.csproj` (currently `Deploy/DeployTargetOs.cs`, `Deploy/DeviceDiscovery.cs`). Do not change
  `SmalltalkBrowser` and do not create a shared library (see `xamarin-migration.mdc`).
```

### 4.5 Step 2 test 8 and Step 4 (lines 113, 116 and 121–122)

In test 6, replace `.sln` entries with `.slnx` entries.

Replace test 8 with:
```markdown
8. Opt-in (`TALKDSL_XAMARIN_BUILD=1`, needs the MAUI Android workload): `dotnet build -f net11.0-android` of the output succeeds for both layouts.
```
Replace the first two Step 4 bullets with:
```markdown
- Show the Step 1 item 5 table. Shared code is linked only (no `TalkDSL.Dashboard.Shared`, no `SmalltalkBrowser` changes).
- Build `src/MigrationDashboard/` with the screens above.
```

### 4.6 `.cursor/rules/talkdsl-appir-primitives.mdc`: globs (line 3)

Insert `src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs,` after `src/St2Native.Core/Emitters/KotlinEmitter.cs,`:
```yaml
globs: src/St2Native.Core/AppIr/**,src/St2Native.Core/Primitives/**,src/St2Native.Core/Analyzers/**,src/TalkDSL.Analyzers/*.cs,src/TalkDSL.Analyzers/*.md,src/TalkDSL.Analyzers/*.csproj,src/St2Native.Core/Emitters/AppIrPrimitiveLoweringEmitter.cs,src/St2Native.Core/Emitters/SelectorMapper.cs,src/St2Native.Core/Emitters/CSharpEmitter.cs,src/St2Native.Core/Emitters/CSharpTranspiler.cs,src/St2Native.Core/Emitters/SwiftEmitter.cs,src/St2Native.Core/Emitters/KotlinEmitter.cs,src/St2Native.Core/Emitters/KotlinAndroidEmitter.cs,src/St2Native.Core/Emitters/StandaloneKotlinBrand.cs,src/St2Native.Core/Emitters/StandaloneSwiftBrand.cs,src/St2Native.Core/Workspace/SmalltalkWorkspace.cs,tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs,tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs,**/talkdsl.interop.json
```

### 4.7 `.cursor/rules/maui-migration.mdc`: stop loading on Xamarin gaps (line 3)

```yaml
globs: src/St2Native.Core/Migration/Maui/**,MauiSamples/**,**/*-TalkDSL/**,tests/St2Native.Core.Tests/Maui*.cs
```
`**/*-TalkDSL/**` already covers the MAUI→TalkDSL `MigrationGaps/`. Before applying, check that no MAUI→TalkDSL output folder lives outside `*-TalkDSL/`.

### 4.8 `.cursor/rules/talkdsl-core.mdc`: trim the always-loaded context

Replace line 8:
```markdown
Scope: `.st` sources, the TalkDSL compiler and interpreter, AppIr, analyzers, and emitters. Tools whose output is not emitted from `.st` (the Xamarin→MAUI migrator) follow their own rule (`xamarin-migration.mdc`).
```
with:
```markdown
Scope: `.st` sources, the TalkDSL compiler and interpreter, AppIr, analyzers, and emitters. Tools whose output is not emitted from `.st` follow their own glob-scoped rule.
```
Replace line 17:
```markdown
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`). Enforcement: `TDSL002` is transitive; `TDSL003` / `TDSL004` check only the render body, so keep helpers pure by hand.
```
with:
```markdown
- `view:dispatch:` / `render:` and helpers reachable from them must be pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`). Only part of this is enforced (see Diagnostics in `talkdsl-appir-primitives.mdc`), so keep helpers pure by hand.
```
Replace the Git section:
```markdown
## Git
- Work directly on `develop`; no `feat/*` branches. PR policy: see `no-create-pr.mdc`.
```
with:
```markdown
## Git
- Work directly on `develop`; no `feat/*` branches.
```
Replace the verification bullet:
```markdown
- After modifying any `.st` file, compiler pass, emitter, `AppIr` / `Primitives`, or `src/TalkDSL.Analyzers`, run `dotnet test` and fix any Roslyn `TDSL001`–`TDSL004` or validator `TDSL_PRIM_*` diagnostics before completing the task.
```
with:
```markdown
- After modifying any `.st` file, compiler pass, emitter, `AppIr` / `Primitives`, `src/St2Native.Core/Analyzers`, or `src/TalkDSL.Analyzers`, run `dotnet test` and fix any Roslyn `TDSL001`–`TDSL004` or validator `TDSL_PRIM_*` diagnostics before completing the task.
```

### 4.9 Optional: `.cursor/rules/sibling-app-repositories.mdc` (line 3)

```yaml
globs: tests/St2Native.Core.Tests/*LogicTests.cs,tests/St2Native.Core.Tests/SiblingApp*.cs,**/*-TalkDSL/Tests/**
```
Only apply this if `*LogicTests.cs` and `SiblingApp*.cs` are where app-test mistakes actually land. Otherwise keep `tests/**` and accept the noise.
