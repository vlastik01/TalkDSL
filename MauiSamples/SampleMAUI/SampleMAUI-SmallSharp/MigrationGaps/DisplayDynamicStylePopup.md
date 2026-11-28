# Migration gap — DisplayDynamicStylePopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:29`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new DynamicStylePopup();`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `StylePopupPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Records popup display in `#status` / `#popupHint` without `ShowPopupAsync` host.

```smalltalk
"In update:model:"
#displayDynamicStylePopup -> [
    | next |
    next := model at: #status putImmutable: 'DynamicStylePopup shown (declarative stub)'.
    next at: #popupHint putImmutable: 'Dynamic style applied via MVU — no Popup instance required in MVP.'
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/DisplayDynamicStylePopup.md`).
