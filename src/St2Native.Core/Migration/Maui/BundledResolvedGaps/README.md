# Bundled MAUI resolved gaps

Status: Resolved markdown shipped with St2Native.Core and merged into every MAUI → SmallSharp migrate (unless `SMALLSHARP_MAUI_RESOLVED_GAPS` isolates the catalog for tests).

Add a new `*.md` here when a gap fix should help **other** projects:

1. Include `- **Status:** Resolved …`
2. Prefer an `## Implemented Smalltalk` fenced block with `#message -> [ … ]` update branches
3. Keep host notes declarative (widget props over Platforms/*.st when possible)

Emitter-level compositions (e.g. `ActivityIndicator`, `AvatarView` in `SmallSharpMvuEmitter`) still belong in C#; these files demote Gaps UI noise and fill hollow `#todoGap` / command stubs via `ApplyCatalogImplementations`.
