---
name: talkdsl-new-primitive
description: Adds a new canonical primitive to TalkDSL across AppIr, Roslyn analyzer metadata, and Native AOT C#, Swift, and Kotlin emitters. Use when the user asks to add a new TalkDSL primitive or platform capability.
---

# Add a Canonical TalkDSL Primitive

1. **Define the contract** with `AppIrPrimitiveContract.Create(...)`:
   - Qualified name `io.talkdsl.<domain>.<Name>` (lowercase namespace segments, final segment starting uppercase); receiver type and selector as written in `.st`.
   - `IsPure` (`true` = deterministic transform, `false` = I/O/OS) and `ExecutionMode` (`Sync` | `Async` | `EventStream`), matching the binding you write in step 4.
   - Inputs and outputs with `AppIrTypes` only (`Unit`, `Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, closed records/unions).
   - Errors: an explicit, non-empty subset of `AppIrErrorKind`. A new kind goes in `src/St2Native.Core/AppIr/AppIrPrimitiveContract.cs` **and** the emitted enums in `AppIrPrimitiveLoweringEmitter.EmitCSharp`, `EmitSwift` and `EmitKotlin`, with the same numeric value.
2. **Register** it in `src/St2Native.Core/Primitives/CanonicalPrimitiveCatalog.cs` (`BuiltIn`), or through a `talkdsl.interop.json` mapping (set `isPure` explicitly; it defaults to `false`).
3. **Purity metadata (two sources, keep them equal):**
   - The catalog contract's `IsPure` drives the `PrimitiveContractValidator` `TDSL_PRIM_PURITY`.
   - The emitted C# binding's `[TalkDslPrimitive(IsPure = <bool>)]` drives the Roslyn `TDSL002`.
4. **Lower all targets** (hand-written bindings; only `RegisteredContracts` is generated):
   - C#: add a static binding in `AppIrPrimitiveLoweringEmitter.EmitCSharp` returning `AppIrResult<T>` (`Task<AppIrResult<T>>` for `Async`), tagged `[TalkDslPrimitive(IsPure = <bool>)]`; add the call-site lowering in `CSharpTranspiler`. No reflection or `dynamic`.
   - Swift (`EmitSwift`): `Result<T, AppIrError>`, `async` for `Async`.
   - Kotlin (`EmitKotlin`): `AppIrResult<T>` sealed class, `suspend` for `Async`.
   - A new emitted runtime type must be added by name to `TrustedRuntimeClassNames` in `TalkDslGuardrailAnalyzer`.
5. **Verify:**
   - `tests/St2Native.Core.Tests/AppIrPrimitiveContractTests.cs`: contract, arity/type (`TDSL_PRIM_*`), validator purity (`TDSL_PRIM_PURITY`), lowering per target.
   - `tests/St2Native.Core.Tests/TalkDslGuardrailAnalyzerTests.cs`: Roslyn `TDSL002` when the primitive is called from `[TalkDslRender]`.
   - Run `dotnet test`.
