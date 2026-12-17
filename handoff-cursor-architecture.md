# TalkDSL Architecture & Guardrail Handoff (`develop` branch)

## Context & Architectural Decisions Locked In
- **Language Syntax:** Keep TalkDSL's Smalltalk-like message-passing and cascade syntax; do **not** replace it with Objective-C syntax. Borrow static safety concepts (optional type annotations, protocol-style primitive contracts, explicit nullability) inside the existing grammar.
- **Thin DSL Boundary:** Keep TalkDSL focused on declarative UI trees (`render:`), MVU `Model` records, `Action` dispatch, and pure state transitions. Move I/O, networking, persistence, OS APIs, and heavy compute into typed, reflection-free **primitives**.
- **Canonical `AppIr` Primitive Contracts:** Define primitives as language-neutral schemas (`Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, closed records/unions, and explicit `Result<T, E>` error enums) so Native AOT C#, Swift, and Kotlin emitters lower them without leaky abstractions.
- **Closed-World & Purity Enforcement:** Enforce compile-time closed-world dispatch and `render:` purity via Roslyn `IOperation` analyzers (`TDSL001`–`TDSL004`), mapping diagnostics back to `.talk` source spans.

---

## Check-Off Implementation Task List

### Phase 1: Cursor Guardrails, Rules & Skills Setup
- [x] Create `.cursor/rules/talkdsl-core.mdc` with `alwaysApply: true` defining TalkDSL syntax boundaries, closed-world constraints, and build verification commands.
- [x] Create `.cursor/rules/talkdsl-appir-primitives.mdc` scoped to `**/AppIr/**` and `**/Primitives/**` enforcing canonical primitive schemas and Native AOT safety.
- [x] Create `.cursor/skills/talkdsl-new-primitive/SKILL.md` to standardize adding new primitives end-to-end across `AppIr`, Roslyn analyzers, and C#/Swift/Kotlin emitters.

### Phase 2: Canonical `AppIr` Primitive Contract & Type Normalization
- [x] Audit existing `AppIr` primitive definitions and replace any C#-specific types (`Task<T>`, `HttpResponseMessage`, `ReadOnlySpan<char>`, raw `Exception`) with canonical IR schema types (`Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `Result<T, E>`).
- [x] Ensure every primitive contract explicitly declares `QualifiedName`, `IsPure` (`bool`), `ExecutionMode` (`Sync` | `Async` | `EventStream`), `InputSchema`, `OutputSchema`, and a closed `ErrorKind` enum.
- [x] Add compile-time validation in the TalkDSL compiler verifying primitive arity, parameter types, and `IsPure` compatibility before target emission.
- [x] Verify Native AOT C# emitter outputs zero `System.Reflection`, `dynamic`, or `Activator.CreateInstance` calls for primitive bindings.
- [x] Verify Swift and Kotlin emitters generate idiomatic value types (`Optional`, `Result` / sealed classes) matching the canonical `AppIr` contract.

### Phase 3: Roslyn Analyzers (`TDSL001`–`TDSL004`) & Source Mapping
- [x] Emit internal compiler marker attributes (`[TalkDslRender]`, `[TalkDslUpdate]`, `[TalkDslPure]`, `[TalkDslPrimitive(IsPure = ...)]`) on lowered C# methods.
- [x] Implement/verify **`TDSL001`** (Closed-World): Flag any `System.Reflection`, `dynamic`, `Activator.CreateInstance`, or unregistered external calls across all lowered TalkDSL methods.
- [x] Implement/verify **`TDSL002`** (Render Purity): Use `RegisterOperationBlockStartAction` on `[TalkDslRender]` methods to flag invocations of any primitive or helper where `IsPure == false`.
- [x] Implement/verify **`TDSL003`** (No External Mutation in Render): Flag `SimpleAssignment`, `CompoundAssignment`, `Increment`, and `Decrement` inside `[TalkDslRender]` unless targeting a non-escaping local variable.
- [x] Implement/verify **`TDSL004`** (Determinism in Render): Flag ambient nondeterministic reads (`DateTime.Now`, `Guid.NewGuid()`, `Random`, `Environment.*`) and `Task.Run` inside `[TalkDslRender]`.
- [x] Add transitive call-graph verification (`RegisterCompilationEndAction`) so calling an impure TalkDSL helper from `render:` reports `TDSL002` on both the helper and the `render:` call site.
- [x] Verify `#line` directives / source map spans map all `TDSL001`–`TDSL004` diagnostics directly back to the exact `.talk` file, line, and column.

### Phase 4: Verification & Test Suite
- [x] Add positive and negative analyzer unit tests (`Microsoft.CodeAnalysis.CSharp.Testing`) covering `TDSL001`–`TDSL004`, including local builder mutations and transitive helper purity.
- [x] Run full solution build and test suite (`dotnet test`) and confirm zero warnings/errors and clean Native AOT publish (`dotnet publish -c Release`).
