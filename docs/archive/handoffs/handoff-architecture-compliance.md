# TalkDSL Architecture Compliance Handoff (current-state ratchet)

## Branch & Safety
- Follow `talkdsl-core.mdc` (work on `develop`) and `no-create-pr.mdc`.
- Do not rewrite `SmalltalkParser`, the emitters, or `AppIr`. `.st` files are the source of truth (`SmalltalkWorkspace` discovers `*.st`).
- Step 1 is read-only. Post the findings, then **stop and wait for user approval** before Step 2.

## Current Architecture (verified baseline)
- `.st` → `SmalltalkParser` → `ClassNode` / `MethodNode` (`St2Native.Core.Ast`) → emitters in `src/St2Native.Core/Emitters/`
  (`SwiftEmitter`, `SwiftIosEmitter`, `KotlinEmitter`, `KotlinAndroidEmitter`, `CSharpEmitter`, `CSharpDesktopEmitter`, `Standalone*`).
  Entry points: `SmalltalkWorkspace.EmitSwift()`, `EmitKotlin()`, `EmitCSharp()`, `EmitCSharpDesktop()`.
- `AppIr` (`src/St2Native.Core/AppIr/`) is the primitive-contract schema only (`AppIrType`, `AppIrPrimitiveContract`),
  used by `CanonicalPrimitiveCatalog`, `PrimitiveContractValidator`, and `AppIrPrimitiveLoweringEmitter`.
- Native AOT scope: `CSharpEmitter` output only. `CSharpDesktopEmitter` is not AOT (`SmalltalkDynamicObject`, `<PublishAot>false</PublishAot>`).
  The compiler assembly `St2Native.Core` is not AOT and references `Microsoft.CodeAnalysis.CSharp`.
- Purity: `PrimitiveContractValidator` (`TDSL_PRIM_*`) on `.st`; `TalkDslGuardrailAnalyzer` (`TDSL001`–`TDSL004`) on emitted C#,
  mapped back through `#line` (emitted only in `NativeEmissionMode.Existing`).

## Step 1: Read-Only Audit
Report, as tables:
1. For each `src/St2Native.Core/Emitters/*.cs`: its `St2Native.Core.*` and `Microsoft.CodeAnalysis*` `using`s.
2. Whether any emitter file references `Microsoft.CodeAnalysis` or `PharoImporter` (Tonel).
3. Whether `src/St2Native.Core/AppIr/*.cs` uses only `System*`, and `Emitters/AppIrPrimitiveLoweringEmitter.cs` uses only `System*`, `St2Native.Core.AppIr`, `St2Native.Core.Primitives`.
4. For each `NativeEmissionMode` (`Existing`, `PureNative`, `Release`, `Standalone`): the first 3 lines of `EmitSwift` / `EmitKotlin` / `EmitCSharp`.
5. `TalkDslAnalyzerRunner.AnalyzeCSharpAsync(ws.EmitCSharp())` results (compiler errors, `TDSL001`–`TDSL004`) for `Existing` and `Release`.

## Step 2: Add `tests/St2Native.Core.Tests/ArchitectureComplianceTests.cs`
xUnit, `namespace St2Native.Core.Tests`. Find the repo root by walking up to `TalkDSL.sln`. Reuse a copy of the `CounterApp`
fixture from `NativeEmissionModeTests.TempProject` (it is `private`; copy it, do not change its visibility in other tests).
1. `Emitters_do_not_use_Roslyn_or_Tonel`: no `src/St2Native.Core/Emitters/*.cs` contains `using Microsoft.CodeAnalysis` or the token `PharoImporter`.
2. `AppIr_and_primitive_lowering_have_closed_dependencies`: the `using` allow-lists from Step 1 item 3.
3. `Catalog_contracts_registered_in_all_targets`: every `CanonicalPrimitiveCatalog.BuiltIn.All[i].QualifiedName` appears in the output of
   `AppIrPrimitiveLoweringEmitter.EmitCSharp`, `EmitSwift`, and `EmitKotlin`.
4. `Emit_is_deterministic`: two fresh `SmalltalkWorkspace` instances over the same fixture produce identical `EmitSwift` / `EmitKotlin` / `EmitCSharp`
   output (normalize `\r\n` to `\n`) in every `NativeEmissionMode`.
5. `Native_aot_csharp_is_closed_world`: for `NativeEmissionMode.Release`, `TalkDslAnalyzerRunner.AnalyzeCSharpAsync(ws.EmitCSharp())`
   has empty `CompilerErrors` and no `TDSL001`.

## Step 3: Fix Only What Fails
- Run `dotnet test --filter "FullyQualifiedName~ArchitectureComplianceTests"`.
- Fix a failing test in the emitter or catalog with the smallest change. Do not split projects, add a new IR, or change `SelectorMapper` JSON (compile-time only).
- Out of scope, needs a user decision first: whole-program AppIr (`AppIrModule`, `SourceSpan`, `AppIrJsonContext`), moving emitters out of
  `St2Native.Core`, a `GENERATED FROM … (sha256:…)` header (conflicts with PureNative/Release/Standalone "zero traces" and `StandaloneSwiftBrand`),
  a `.talk` extension, and a `.nwt` importer.

## Done Criteria
- The filtered `ArchitectureComplianceTests` run passes.
- Full `dotnet test` passes with no `TDSL001`–`TDSL004` or `TDSL_PRIM_*` diagnostics.
- The summary lists every file inspected, every violation found, and the exact fix applied.
