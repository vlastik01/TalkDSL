# Migration gap — OnShowPopupContent

- **Category:** `Other`
- **Source:** `PopupsViewModel` `ShowPopupAsync<PopupContentViewModel>`
- **Message:** Unsupported ReturnStatement from popup service.
- **Status:** Resolved (bundled SmallSharp catalog).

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

- Prefer declarative MVU in `PopupsPageApp` over Platforms/*.st.
- Catalog symbol: `#showPopupContent` (also ` #todoGap` when subject matches).
