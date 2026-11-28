# Migration gap — DisplayPopup

- **Category:** `Other`
- **Source:** `PopupPositionViewModel.DisplayPopup` (`LayoutOptions` locals + position switch)
- **Message:** Unsupported local `LayoutOptions` declaration.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Encode popup anchor as a string/symbol on the message (`#value`). Map MAUI `PopupPosition` to vertical/horizontal alignment labels in `#status` or `#popupMessage`.

```smalltalk
"In update:model:"
#displayPopup -> [
    | pos |
    pos := (msg at: #value) asString.
    model
        at: #lastPopupPosition putImmutable: pos;
        at: #status putImmutable: ('Popup at ' , pos)
].
```

## Host / emitter notes

- Real `ShowPopup` is a platform host; sample uses status text + optional overlay `Card`.
- Dispatch `#{ #type -> #displayPopup. #value -> 'TopLeft' }` from position buttons.