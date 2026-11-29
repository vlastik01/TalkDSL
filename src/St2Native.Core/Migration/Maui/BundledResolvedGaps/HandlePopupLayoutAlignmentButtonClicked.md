# Migration gap — HandlePopupLayoutAlignmentButtonClicked

- **Category:** `Other`
- **Source:** `PopupsPage` gallery navigation button
- **Message:** Popup sample chooser button needs declarative drill-in instead of imperative navigation.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `HandlePopup*ButtonClicked` handlers that open sample pages share the same pattern.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #status -> ''.
    #navigateTo -> ''
}.

"In update:model:"
#handlePopupLayoutAlignmentButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open PopupLayoutAlignment'.
    next at: #navigateTo putImmutable: 'PopupLayoutAlignment'
].
```

## Host / emitter notes

- Use `#navigateTo` only for drill-in pages; keep actual popup-show buttons on their local `#status` / overlay state.
- This separates page navigation from popup display logic.
