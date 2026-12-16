#!/usr/bin/env bash
set -euo pipefail

mkdir -p .cursor/rules .cursor/skills/talkdsl-new-primitive

cat <<'EOF' > handoff-cursor-architecture.md
# TalkDSL Architecture & Guardrail Handoff (`develop` branch)

## Context & Architectural Decisions Locked In
- **Language Syntax:** Keep TalkDSL's Smalltalk-like message-passing and cascade syntax; do **not** replace it with Objective-C syntax. Borrow static safety concepts (optional type annotations, protocol-style primitive contracts, explicit nullability) inside the existing grammar.
- **Thin DSL Boundary:** Keep TalkDSL focused on declarative UI trees (`render:`), MVU `Model` records, `Action` dispatch, and pure state transitions. Move I/O, networking, persistence, OS APIs, and heavy compute into typed, reflection-free **primitives**.
- **Canonical `AppIr` Primitive Contracts:** Define primitives as language-neutral schemas (`Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, closed records/unions, and explicit `Result<T, E>` error enums) so Native AOT C#, Swift, and Kotlin emitters lower them without leaky abstractions.
- **Closed-World & Purity Enforcement:** Enforce compile-time closed-world dispatch and `render:` purity via Roslyn `IOperation` analyzers (`TDSL001`–`TDSL004`), mapping diagnostics back to `.talk` source spans.

---

## Check-Off Implementation Task List

### Phase 1: Cursor Guardrails, Rules & Skills Setup
- [ ] Create `.cursor/rules/talkdsl-core.mdc` with `alwaysApply: true` defining TalkDSL syntax boundaries, closed-world constraints, and build verification commands.
- [ ] Create `.cursor/rules/talkdsl-appir-primitives.mdc` scoped to `**/AppIr/**` and `**/Primitives/**` enforcing canonical primitive schemas and Native AOT safety.
- [ ] Create `.cursor/skills/talkdsl-new-primitive/SKILL.md` to standardize adding new primitives end-to-end across `AppIr`, Roslyn analyzers, and C#/Swift/Kotlin emitters.

### Phase 2: Canonical `AppIr` Primitive Contract & Type Normalization
- [ ] Audit existing `AppIr` primitive definitions and replace any C#-specific types (`Task<T>`, `HttpResponseMessage`, `ReadOnlySpan<char>`, raw `Exception`) with canonical IR schema types (`Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `Result<T, E>`).
- [ ] Ensure every primitive contract explicitly declares `QualifiedName`, `IsPure` (`bool`), `ExecutionMode` (`Sync` | `Async` | `EventStream`), `InputSchema`, `OutputSchema`, and a closed `ErrorKind` enum.
- [ ] Add compile-time validation in the TalkDSL compiler verifying primitive arity, parameter types, and `IsPure` compatibility before target emission.
- [ ] Verify Native AOT C# emitter outputs zero `System.Reflection`, `dynamic`, or `Activator.CreateInstance` calls for primitive bindings.
- [ ] Verify Swift and Kotlin emitters generate idiomatic value types (`Optional`, `Result` / sealed classes) matching the canonical `AppIr` contract.

### Phase 3: Roslyn Analyzers (`TDSL001`–`TDSL004`) & Source Mapping
- [ ] Emit internal compiler marker attributes (`[TalkDslRender]`, `[TalkDslUpdate]`, `[TalkDslPure]`, `[TalkDslPrimitive(IsPure = ...)]`) on lowered C# methods.
- [ ] Implement/verify **`TDSL001`** (Closed-World): Flag any `System.Reflection`, `dynamic`, `Activator.CreateInstance`, or unregistered external calls across all lowered TalkDSL methods.
- [ ] Implement/verify **`TDSL002`** (Render Purity): Use `RegisterOperationBlockStartAction` on `[TalkDslRender]` methods to flag invocations of any primitive or helper where `IsPure == false`.
- [ ] Implement/verify **`TDSL003`** (No External Mutation in Render): Flag `SimpleAssignment`, `CompoundAssignment`, `Increment`, and `Decrement` inside `[TalkDslRender]` unless targeting a non-escaping local variable.
- [ ] Implement/verify **`TDSL004`** (Determinism in Render): Flag ambient nondeterministic reads (`DateTime.Now`, `Guid.NewGuid()`, `Random`, `Environment.*`) and `Task.Run` inside `[TalkDslRender]`.
- [ ] Add transitive call-graph verification (`RegisterCompilationEndAction`) so calling an impure TalkDSL helper from `render:` reports `TDSL002` on both the helper and the `render:` call site.
- [ ] Verify `#line` directives / source map spans map all `TDSL001`–`TDSL004` diagnostics directly back to the exact `.talk` file, line, and column.

### Phase 4: Verification & Test Suite
- [ ] Add positive and negative analyzer unit tests (`Microsoft.CodeAnalysis.CSharp.Testing`) covering `TDSL001`–`TDSL004`, including local builder mutations and transitive helper purity.
- [ ] Run full solution build and test suite (`dotnet test`) and confirm zero warnings/errors and clean Native AOT publish (`dotnet publish -c Release`).
EOF

cat <<'EOF' > .cursor/rules/talkdsl-core.mdc
---
description: Core TalkDSL syntax, MVU architecture, closed-world constraints, and verification workflow.
alwaysApply: true
---

# TalkDSL Core Guardrails

## Language & Architecture Boundaries
- TalkDSL uses a bounded Smalltalk-like syntax (keyword messages and `;` cascades). Never introduce Objective-C bracket syntax, C headers, or standard Smalltalk dynamic reflection (`perform:`, `doesNotUnderstand:`, `become:`).
- Keep TalkDSL code thin: use it only for declarative UI trees (`render:`), MVU `Model` records, `Action` dispatch, and pure state logic.
- Isolate all I/O, HTTP, database/file access, OS APIs, and heavy compute behind typed **Primitives**.

## Purity & Native AOT Rules
- `render:` methods and any helper reachable from `render:` must be 100% pure and deterministic (no impure primitives, no field/global mutation, no `DateTime.Now` / `Guid.NewGuid()` / `Random`).
- Side-effecting primitives may only be invoked from `update:` action handlers and must return results back into MVU via typed completion actions.
- Target C# output must be 100% Native AOT compatible: zero `System.Reflection`, zero `dynamic`, zero `Activator.CreateInstance`, and zero reflection-based JSON serialization.

## Mandatory Verification Loop
- After modifying any `.talk` file, compiler pass, emitter, or Roslyn analyzer, run `dotnet test` in the terminal and fix any `TDSL001`–`TDSL004` diagnostics before completing the task.
EOF

cat <<'EOF' > .cursor/rules/talkdsl-appir-primitives.mdc
---
description: Canonical AppIr primitive contract schema and multi-target lowering rules.
globs: ["**/AppIr/**", "**/Primitives/**", "**/Emitters/**"]
alwaysApply: false
---

# Canonical `AppIr` Primitive Contracts

- Define every primitive contract in `AppIr` using closed, language-neutral schema types only: `Bool`, `Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, `Map<String, T>`, and declared closed records/unions.
- Never leak platform-specific types (`Task<T>`, `HttpResponseMessage`, `ReadOnlySpan<char>`, `URLSession`, `OkHttpClient`, raw `Exception`/`Throwable`) into `AppIr` contracts.
- Every primitive contract must specify `IsPure` (`true` | `false`), `ExecutionMode` (`Sync` | `Async` | `EventStream`), and an explicit `Result<T, ErrorKind>` union with a closed `ErrorKind` enum.
- When adding or changing a primitive contract, update all three target emitters (Native AOT C#, Swift, Kotlin) and corresponding analyzer metadata in the same change.
EOF

cat <<'EOF' > .cursor/skills/talkdsl-new-primitive/SKILL.md
---
name: talkdsl-new-primitive
description: Adds a new canonical primitive to TalkDSL across AppIr, Roslyn analyzer metadata, and Native AOT C#, Swift, and Kotlin emitters. Use when the user asks to add a new TalkDSL primitive or platform capability.
---

# Add a Canonical TalkDSL Primitive

Follow these steps in order whenever adding a new primitive:

1. **Define the Canonical `AppIr` Contract:**
   - Assign a qualified name (e.g., `io.talkdsl.<domain>.<Name>`).
   - Declare `IsPure` (`true` for deterministic transforms; `false` for I/O or OS effects) and `ExecutionMode` (`Sync`, `Async`, or `EventStream`).
   - Specify inputs and outputs using closed `AppIr` schema types (`Int64`, `Float64`, `String`, `Bytes`, `Optional<T>`, `List<T>`, closed records) and a closed `ErrorKind` enum.
2. **Register Analyzer Metadata:**
   - Ensure the generated C# primitive binding carries `[TalkDslPrimitive(IsPure = <bool>)]` so `TDSL002` enforces `render:` purity automatically.
3. **Implement Target Lowerings:**
   - **Native AOT C#:** Emit strongly typed structs/records and direct static/interface calls without `System.Reflection` or `dynamic`.
   - **Swift:** Emit native Swift structs/enums and `async` / `@Sendable` bindings mapping `Optional` and `Result`.
   - **Kotlin:** Emit Kotlin `data` / `sealed` classes and `suspend` / callback bindings mapping nullable types and sealed results.
4. **Verify:**
   - Add a compiler lowering test and an analyzer purity test (`TDSL002`), then run `dotnet test`.
EOF

echo "Created TalkDSL handoff, rules, and skill files."
