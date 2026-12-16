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
