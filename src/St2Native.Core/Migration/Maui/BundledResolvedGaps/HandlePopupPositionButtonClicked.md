# Migration gap — HandlePopupPositionButtonClicked

- **Category:** `Other`
- **Source:** `PopupsPage` gallery “Custom Positioning Popup”
- **Message:** Popup sample chooser button needs declarative drill-in instead of imperative navigation.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `HandlePopup*ButtonClicked` handlers that open sample pages share the same pattern.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #status -> ''.
    #navigateTo -> ''.
    #drillModel -> nil
}.

"In update:model:"
#handlePopupPositionButtonClicked -> [
    self openDrill: 'PopupPosition' status: 'Open PopupPosition' model: model
].
```

## Host / emitter notes

- `#navigateTo` → `PopupPosition` for `AppShellApp` sample switch.
- When Live entry is `PopupsPageApp`, also seed `#drillModel` and host `PopupPositionPageApp` inline (`drillView:`).
- Position chrome lives on `PopupPositionPageApp` / `DisplayPopup.md` (`ModalLayer` + green 100×100 card).
