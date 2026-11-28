# Migration gap — OnIsKeyboardShowing

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Extensions/KeyboardExtensionsViewModel.cs:17`
- **Message:** Complex conditional statement: `if (view.IsSoftKeyboardShowing()) { OperationResult = ...`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `KeyboardExtensionsPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Uses `#keyboardVisible` model flag instead of platform API.

```smalltalk
"In update:model:"
#isKeyboardShowing -> [
    | showing next |
    showing := (model at: #keyboardVisible) == true.
    next := model at: #operationResult putImmutable: (
        showing ifTrue: [ 'Soft Input Is Currently Showing' ] ifFalse: [ 'Soft Input Is Not Showing' ]
    ).
    next at: #status putImmutable: 'keyboard check'
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/OnIsKeyboardShowing.md`).
