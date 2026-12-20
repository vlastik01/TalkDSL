# Migration gap — SwitchBoolConverter

- **Category:** `Other`
- **Source:** MAUI `Switch` plus `BoolToObjectConverter` on Label Text, TextColor, and Style
- **Message:** Switches were unbound and labels showed an empty `#isToggled`.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` named switch keys).

## Implemented Smalltalk

Each named Switch owns `#switch1` (and `#switch2`, `#switch3`). The converter label reads that key.

```smalltalk
"In init"
#switch1 -> false.
#switch2 -> false.
#switch3 -> false.

"In update:model:"
#setSwitch1 -> [
    model at: #switch1 putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Switch new
    isOn: (model at: #switch1);
    onChange: [ :val | dispatch value: #{ #type -> #setSwitch1. #value -> val } ];
    yourself);
add: (Label new
    text: (((model at: #switch1) == true) ifTrue: [ 'Of course!' ] ifFalse: [ 'No way!' ]);
    yourself).
add: (Label new
    text: (((model at: #switch3) == true) ifTrue: [ 'Indubitably!' ] ifFalse: [ 'Maybe later' ]);
    fontFamily: (((model at: #switch3) == true) ifTrue: [ 'InterBoldItalic' ] ifFalse: [ 'InterRegular' ]);
    italic: ((model at: #switch3) == true);
    bold: ((model at: #switch3) == true);
    yourself).
```

A BoolToObjectConverter Style picks FontFamily and FontAttributes with the switch. The false style is InterRegular, not the true style's italic face.
