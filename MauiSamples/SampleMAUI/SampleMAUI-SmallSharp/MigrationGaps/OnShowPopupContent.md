# Migration gap — OnShowPopupContent

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/PopupsViewModel.cs:33`
- **Message:** Unsupported ReturnStatement from popup service.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `PopupsPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

MVU flag + status instead of returning `Task` from `update:model:`.

```smalltalk
"In update:model:"
#showPopupContent -> [
    | next |
    next := model at: #status putImmutable: 'PopupContentViewModel shown'.
    next at: #popupContentVisible putImmutable: true
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/OnShowPopupContent.md`).
