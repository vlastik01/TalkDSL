# Migration gap — DisplayDynamicStylePopup

- **Category:** `Other`
- **Source:** `StylePopupViewModel` `new DynamicStylePopup()`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new DynamicStylePopup();`
- **Status:** Resolved (bundled SmallSharp catalog).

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

- Prefer declarative MVU in `StylePopupPageApp` over Platforms/*.st.
- Catalog symbol: `#displayDynamicStylePopup` (also ` #todoGap` when subject matches).
