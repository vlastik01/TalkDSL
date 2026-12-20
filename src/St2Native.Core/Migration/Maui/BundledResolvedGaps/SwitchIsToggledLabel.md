# Migration gap — SwitchIsToggledLabel

- **Category:** `Other`
- **Source:** MAUI ControlGallery `SwitchDemoPage` (Switch + DataTrigger on `IsToggled`)
- **Message:** Unbound Switch; hollow `#isToggledTrigger` match always showed False.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#isToggled -> false.

"In update:model:"
#setIsToggled -> [
    model at: #isToggled putImmutable: ((msg at: #value) == true)
].

"In view:dispatch:"
add: (Switch new
    isOn: (model at: #isToggled);
    onChange: [ :val | dispatch value: #{ #type -> #setIsToggled. #value -> val } ];
    yourself);
add: (Label new
    text: (((model at: #isToggled) == true) ifTrue: [ 'Switch is now True' ] ifFalse: [ 'Switch is now False' ]);
    yourself);
```

## Host / emitter notes

- Prefer live `ifTrue:ifFalse:` over hoisted `#isToggledTrigger` VisualState match.
- `MauiProjectScanner` / `TalkDSLMvuEmitter` detect "Switch is now True/False" + `IsToggled`.
