# Migration gap — RadioButtonChoiceLabels

- **Category:** `Input`
- **Source:** MAUI `RadioButton` `CheckedChanged` updating `You have chosen: {Content}` labels (ControlGallery RadioButton demo)
- **Message:** Migrated radios had no `onChange:`; result labels stayed static `"You have chosen:"`.
- **Status:** Resolved (bundled TalkDSL catalog + Live host).

## Implemented Smalltalk

```smalltalk
#colorChoice -> ''.
#fruitChoice -> ''.
#colorStatus -> 'You have chosen:'.
#fruitStatus -> 'You have chosen:'.

#selectColorChoice -> [
    | next choice |
    choice := (msg at: #value) asString.
    next := model at: #colorChoice putImmutable: choice.
    next at: #colorStatus putImmutable: ('You have chosen: ' , choice)
].

RadioButton new
    text: 'Red';
    group: 'colors';
    isChecked: (((model at: #colorChoice) asString) = 'Red');
    onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{ #type -> #selectColorChoice. #value -> 'Red' } ] ];
    yourself
```

## Host / emitter notes

`MauiProjectScanner` sets `HasRadioButtonChoiceLabels` for `OnColorsRadioButtonCheckedChanged` / `OnFruitsRadioButtonCheckedChanged`. `TalkDSLMvuEmitter` seeds choice/status keys, emits `#selectColorChoice` / `#selectFruitChoice`, binds `colorLabel` / `fruitLabel`, and wires each radio’s `onChange:` with its `Content`. Live fires `onChange` only when checked becomes true.
