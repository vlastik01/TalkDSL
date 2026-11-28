# Migration gap — CheckBox

- **Category:** `Other`
- **Source:** MAUI `CheckBox` (`IsChecked`)
- **Message:** No first-class CheckBox widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `SmallSharpMvuEmitter` Switch mapping). Sibling `CheckBox_*` share subject.

## Implemented Smalltalk

MAUI `CheckBox` → `Switch` with `isOn:` / `onChange:` and `#isChecked` (or bound path).

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#setIsChecked -> [
    model at: #isChecked putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Switch new
    isOn: (model at: #isChecked);
    onChange: [ :val | dispatch value: #{ #type -> #setIsChecked. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Prefer `Switch` over Platforms/*.st or a custom CheckBox widget.
