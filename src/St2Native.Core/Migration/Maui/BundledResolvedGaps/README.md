# Bundled MAUI resolved gaps

Status: Resolved markdown shipped with St2Native.Core and merged into every MAUI → TalkDSL migrate (unless `TALKDSL_MAUI_RESOLVED_GAPS` isolates the catalog for tests).

Add a new `*.md` here when a gap fix should help **other** projects:

1. Include `- **Status:** Resolved …`
2. Prefer an `## Implemented Smalltalk` fenced block with `#message -> [ … ]` update branches
3. Keep host notes declarative (widget props over Platforms/*.st when possible)

## Remigrate contracts

Resolved gaps that participate in `MauiBehaviorRemigrateContracts` (batch-1 Live parity) **must** ship either:

- a fenced `#msg -> [ … ]` branch that `ApplyCatalogImplementations` can paste onto hollow stubs (must contain real `putImmutable:` / `addImmutable:` — not TODO placeholders), **or**
- a hoister mapping that bakes a declarative prop (e.g. `selectAllOnFocus:`, `tintColor:`, `focusKey:` / `nextFocusKey:`) so the emitter writes the cascade without a stub.

Enforcement: `tests/St2Native.Core.Tests/MauiBehaviorRemigrateContractTests.cs`. When you fix a new behavior, add a registry entry + contract test — do not rely on `.cursor/rules` alone.

Emitter-level compositions (e.g. `AvatarView`, `BugBoard` / Board same-cell `Overlay` in `TalkDSLMvuEmitter`) still belong in C#; these files demote Gaps UI noise and fill hollow `#todoGap` / command stubs via `ApplyCatalogImplementations`.

Reusable first-class widgets must also appear in `BuiltInClassCatalog` + Live/desktop hosts, with a `MauiBehaviorRemigrateContracts` batch-1 entry when Live parity matters (see `Spinner` / MAUI `ActivityIndicator`, `BugBoard`, `CameraView`, `EasingCard`).
