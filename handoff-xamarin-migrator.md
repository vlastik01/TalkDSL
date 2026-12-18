# XamarinMigrator Handoff — Xamarin.Forms MVVM → .NET MAUI MVVM (minimal change)

## Goal
Port a Xamarin.Forms MVVM app to a .NET MAUI MVVM app so that the team's code stays familiar:
same ViewModels, models, services, folder names, class names, comments and formatting, with only the
edits MAUI requires. The user picks the output layout: **single project** or **multi-project**
(shared library + one head per platform).

This is a C#/XAML → C#/XAML rewrite. It does **not** go through TalkDSL: no `.st`, no MVU, no
`TalkDSLMvuEmitter`, no native emitters. (MAUI → TalkDSL stays a separate, later, optional step via `MauiMigrator`.)
The tool comes with a desktop **Migration Dashboard**, like `SmalltalkBrowser`, that reuses its non-Smalltalk features.

## Output policy: ordinary MAUI .NET (reflection allowed)
- The **only** emitted code is a normal .NET MAUI app (C# + XAML + `.csproj`). No Swift, Kotlin, Native AOT C#, or `.st`.
- Reflection is allowed, as in the original Xamarin app: runtime XAML bindings, `DependencyService`, MVVM libraries that
  use reflection, `INotifyPropertyChanged` by name. Do not add `<PublishAot>true</PublishAot>`, compiled-binding
  requirements, or trimming annotations the Xamarin app did not have.
- The Native AOT / no-reflection rules (`talkdsl-core.mdc` C# AOT bullet, `talkdsl-no-reflection-emit.mdc`) apply to the
  TalkDSL emitters only, **not** to XamarinMigrator output. Write the output to `<outputDir>/<AppName>.Maui/`, never under a
  `Generated/` folder (that glob loads the no-reflection rule).
- Add a glob-scoped rule `.cursor/rules/xamarin-migration.mdc` (globs: `src/St2Native.Core/Migration/Xamarin/**`,
  `src/MigrationDashboard/**`, `tests/St2Native.Core.Tests/XamarinMigrator*.cs`) stating this policy and the minimal-change goal.
- The migrator itself (in `St2Native.Core`) follows the normal repo rules.

## Branch & Safety
- Follow `talkdsl-core.mdc` (work on `develop`) and `no-create-pr.mdc`.
- Do not change `MauiMigrator`, the `.st` pipeline, the emitters, or `AppIr`.
- Never modify the Xamarin source in place. Always write to a separate output directory.
- Step 1 is read-only. Post the findings, then **stop and wait for user approval** before Step 2.

## Design
- **Location:** `src/St2Native.Core/Migration/Xamarin/` (namespace `St2Native.Core.Migration.Xamarin`),
  next to `Migration/Maui/`. Entry point: `XamarinMigrator.Migrate(string xamarinSolutionDir, string outputDir, XamarinMigrationOptions options)`
  returning a `XamarinMigrationResult` (files written, gaps written, warnings).
- **Options:** `XamarinProjectLayout Layout` = `SingleProject` | `MultiProject`. (No compatibility-renderer option: MAUI 11 has
  no stable `Microsoft.Maui.Controls.Compatibility` package and no `AddCompatibilityRenderer`.)
- **CLI:** `st2native migrate-xamarin <xamarinSolutionDir> <outputDir> [--layout single|multi]`,
  added to `src/St2Native.Cli/Program.cs` next to `migrate-maui`.
- **Minimal diffs:** rewrite C# with Roslyn `CSharpSyntaxRewriter` (preserve trivia: comments, blank lines,
  indentation) and XAML with `System.Xml.Linq` (`LoadOptions.PreserveWhitespace`). Only touch nodes that must change.
  A file with nothing to change is copied byte-for-byte.
- **Gaps:** anything not converted automatically gets a `MigrationGaps/<Category>_<Subject>.md` in the output, written by the
  Xamarin migrator itself (not `MauiGapSuggestionBuilder` / `MauiResolvedGapStore.LoadCatalog`, which merge the MAUI→TalkDSL catalog):
  `- **Category:**`, `- **Source:**`, `- **Message:**`, `- **Status:** Open`, `## What to do`, `## Agent prompt`. Resolved
  detection stays compatible with `MauiResolvedGapStore.IsResolvedMarkdown`. Do not invent replacement APIs.

## Migration Dashboard
A separate Avalonia desktop app, `src/MigrationDashboard/` (added to `TalkDSL.sln`), referencing `St2Native.Core`.
It is **not** a mode inside `SmalltalkBrowser`, and has no Smalltalk browser, Eval, debugger, visual designer, or Live preview.

Screens:
| Screen | Purpose | Reuse from SmalltalkBrowser |
|---|---|---|
| Source & options | Pick the Xamarin solution folder and output folder; choose layout (single / multi); **Migrate** button | "Import MAUI…" folder-picker flow |
| Manifest | Project tree of the output: files converted, copied unchanged, added (`MauiProgram.cs`, project files), moved (platform code, resources) | "Project Extraction Manifest" tab |
| Diff | Side-by-side Xamarin vs MAUI view of the selected file (read-only AvaloniaEdit), so the team can see how small the changes are | AvaloniaEdit setup used by the "Extracted …" code tabs |
| Migration Gaps | List of `MigrationGaps/*.md` with Show resolved, Reload, Open gap file, Copy what to do, Copy agent prompt | "Migration Gaps" tab (logic in `SystemBrowserViewModel.LoadMigrationGaps`; rewritten, not moved) |
| Build & Deploy | `dotnet build -t:Run` for the platforms present in the output (Android, iOS); devices from `DeviceDiscovery` (Android via adb, physical iOS devices only); command lines from `MauiDeployCommand` | `Deploy/DeviceDiscovery.cs`, `Deploy/DeployTargetOs.cs` (linked, not moved) |
| Log | Migrator, build and deploy output | "Transcript & Trace" pane (log part only) |

Reuse rules:
- Move reusable, non-Smalltalk code into a shared library `src/TalkDSL.Dashboard.Shared/` (Avalonia class library) only when it
  can move **without behavior change** to `SmalltalkBrowser` (for example `DeviceDiscovery`, `DeployTargetOs`, a gap-list view
  and its view model). `SmalltalkBrowser` then references the shared library.
- If a feature is tangled inside `MainWindow.axaml.cs` (about 11,000 lines), do **not** refactor `SmalltalkBrowser` to extract it.
  Write a small new version in the dashboard and note it in the summary as a candidate for later extraction.
- MAUI deploy uses `dotnet build -t:Run -f <tfm>` with the device id from `DeviceDiscovery`; do not reuse `NativeDeployer`'s
  Swift/Kotlin paths.
- Use MVVM view models (`CommunityToolkit.Mvvm`, already used by `SmalltalkBrowser`) with all logic in view models, so they
  can be unit-tested headless.

## Conversion scope (first version)
| Area | Conversion |
|---|---|
| Project files | SDK-style MAUI `.csproj` (`UseMaui`, `SingleProject` for the single layout, target frameworks per platform); `PackageReference` mapping for known packages, unknown ones listed in a gap |
| Layout `SingleProject` | One project; platform code and resources from `*.Android` / `*.iOS` heads move to `Platforms/Android`, `Platforms/iOS` (same relative paths). Shared-project fonts stay `EmbeddedResource` so `ExportFont` keeps working unchanged |
| Layout `MultiProject` | Shared class library (the former Xamarin.Forms shared project: ViewModels, models, services, views) + one MAUI head per platform, mirroring the Xamarin solution structure; `.sln` updated |
| Startup | Generate `MauiProgram.cs` (`CreateMauiApp`, `UseMauiApp<App>()`, fonts from `ExportFont` attributes); keep `App.xaml(.cs)`; drop `Forms.Init` / `LoadApplication` from platform heads |
| C# namespaces | `Xamarin.Forms` → `Microsoft.Maui.Controls` (+ `Microsoft.Maui.Controls.Xaml`, `Microsoft.Maui.Graphics` where types require it); `Xamarin.Essentials` → the matching `Microsoft.Maui.*` namespaces |
| XAML | Default `xmlns` → `http://schemas.microsoft.com/dotnet/2021/maui`; `clr-namespace` / `assembly` references renamed to match the new projects |
| `DependencyService` | `[assembly: Dependency(typeof(X))]` → `builder.Services.AddSingleton<IX, X>()` in `MauiProgram.cs`; `DependencyService.Get<IX>()` call sites left working (MAUI still supports them) and listed in a gap suggesting constructor injection |
| Custom renderers / effects | Copied byte-for-byte, excluded with `<Compile Remove>` + `<None Include>`, and a `Renderer_*` gap "port to handler" (no compatibility renderers in MAUI 11) |
| Platform minimums | Android `minSdkVersion` / `SupportedOSPlatformVersion` raised to 24, iOS `MinimumOSVersion` to 15.0; iOS `UIApplicationSceneManifest` + `SceneDelegate` added (required by the iOS 27 SDK) |
| ViewModels / models / services | Unchanged except `using` lines. `INotifyPropertyChanged`, `ICommand`, `Command`, MVVM libraries (MvvmCross, Prism, MvvmLight, CommunityToolkit) are kept as-is; packages without MAUI support get a gap |
| Known renamed APIs | `Color.<Name>` → `Colors.<Name>`. APIs that still compile but are obsolete (`Device.*`, `MessagingCenter`) are left unchanged and listed in `Modernize_ObsoleteApis`; removed members (`Color.Default`, `Color.Accent`, `Application.Properties`) → gap |

Out of scope for the first version (gap only): `RelativeLayout`, `Frame` → `Border` restyling, `ListView` → `CollectionView`,
platform-specific bindings libraries, Xamarin.UITest projects.

## Step 1: Read-Only Audit
Report, as tables:
1. The current MAUI migrator structure in `src/St2Native.Core/Migration/Maui/` that can be reused or mirrored
   (`MauiProjectScanner`, `MauiResolvedGapStore`, gap file format, `MauiMigrationModels`) — and what must **not** be reused (`TalkDSLMvuEmitter`, `.st` writers).
2. How `src/St2Native.Cli/Program.cs` dispatches `migrate-maui`, and where `migrate-xamarin` would go.
3. Whether `Microsoft.CodeAnalysis.CSharp` (already referenced by `St2Native.Core`) is enough for the C# rewriter.
4. Which test patterns to copy (temp-directory fixtures like `NativeEmissionModeTests.TempProject`, contract tests like `MauiBehaviorRemigrateContractTests`).
5. For each dashboard screen above: the `SmalltalkBrowser` code that implements the reusable part (file, class, line range), and
   whether it can move to `TalkDSL.Dashboard.Shared` without behavior change (**movable**) or is tangled in `MainWindow.axaml.cs`
   (**rewrite in dashboard**).
6. Confirm the no-reflection rules' globs do not cover `src/St2Native.Core/Migration/Xamarin/**`, `src/MigrationDashboard/**`, or the output folder.

## Step 2: Implement + tests (`tests/St2Native.Core.Tests/XamarinMigrator*Tests.cs`)
Build a small synthetic Xamarin.Forms fixture in a temp directory (shared project + Android and iOS heads, one page with
XAML + code-behind, one ViewModel with `INotifyPropertyChanged` + `Command`, one `DependencyService` interface/implementation,
one custom renderer, one `ExportFont`). Tests:
1. `ViewModels_are_unchanged_except_usings`: diff of every ViewModel/model/service file differs only in `using` lines.
2. `Untouched_files_are_copied_byte_for_byte`.
3. `Xaml_uses_maui_namespace` and `CSharp_has_no_Xamarin_Forms_references` (except inside gap files).
4. `DependencyService_registrations_move_to_MauiProgram`.
5. `Custom_renderer_is_copied_excluded_from_build_and_reported`.
6. `SingleProject_layout` and `MultiProject_layout`: expected project files, folders and `.sln` entries for each option.
7. `Migration_is_deterministic`: two runs over the same fixture produce identical output trees.
8. Optional, skipped when the MAUI workload is missing: `dotnet build` of the output succeeds.
9. `Output_keeps_reflection_based_code`: a ViewModel using reflection (for example `PropertyChanged` by name) and a
   `DependencyService` call are carried over unchanged, and no `<PublishAot>` is added.

## Step 3: Fix only what fails
- Run `dotnet test --filter "FullyQualifiedName~XamarinMigrator"`, then the full `dotnet test`.
- Fix failures in `Migration/Xamarin/` with the smallest change. Do not touch `Migration/Maui/` behavior.

## Step 4: Migration Dashboard
- Show the Step 1 item 5 table and **wait for approval** of what moves to `TalkDSL.Dashboard.Shared` before moving any `SmalltalkBrowser` code.
- Build `src/MigrationDashboard/` with the screens above; add the shared library only for approved **movable** pieces.
- View models live in the non-UI library `src/MigrationDashboard.ViewModels/` (referenced by `St2Native.Core.Tests`); the
  window is `MigrationDashboardWindow` (avoids the `**/MainWindow.axaml.cs` Flyout rule glob).
- Tests (`tests/St2Native.Core.Tests/MigrationDashboard*Tests.cs`, view models only, headless): migrating the fixture fills the
  manifest and gap list; selecting a file produces both diff sides; the deploy command line is `dotnet build -t:Run -f <tfm>` with the chosen device id.
- If any `SmalltalkBrowser` code moved, rebuild and launch `SmalltalkBrowser` and confirm Deploy and Migration Gaps still work.
  Do not `pkill -f 'SmalltalkBrowser '`; stop only the PID you started.

## Done Criteria
- All `XamarinMigrator*Tests` and `MigrationDashboard*Tests` pass; full `dotnet test` stays green.
- `st2native migrate-xamarin` and the dashboard both migrate the fixture for both layouts.
- `SmalltalkBrowser` behaves as before.
- Summary lists files added, the conversion table actually implemented, every case left as a gap, and which dashboard
  features were shared vs rewritten.
