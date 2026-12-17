# Migration gap — Decimal keypad commands

- **Category:** `Other`
- **Source:** `DecimalKeypadViewModel` Clear / Backspace / Digit
- **Status:** Resolved
- **Message:** Keypad commands edit the entry string and CanExecute disables buttons.

## Implemented Smalltalk

```smalltalk
#clear -> [
    model at: #entry putImmutable: '0'
].
#backspace -> [
    | next sliced |
    sliced := (((model at: #entry) asString) copyFrom: 1 to: ((((model at: #entry) asString) size) - 1)).
    next := model at: #entry putImmutable: sliced.
    ((((next at: #entry) asString) = '') ifTrue: [ next at: #entry putImmutable: '0' ] ifFalse: [ next ])
].
#digit -> [
    | next |
    next := model at: #entry putImmutable: ((((model at: #entry) asString) , ((msg at: #value) asString))).
    (((((next at: #entry) asString) beginsWith: '0') and: [ ((((next at: #entry) asString) beginsWith: '0.') not) ])
        ifTrue: [ next at: #entry putImmutable: (((next at: #entry) asString) copyFrom: 2 to: (((next at: #entry) asString) size)) ]
        ifFalse: [ next ])
]
```

## Host / emitter notes

- `RefreshCanExecutes` / `ChangeCanExecute` are no-ops. The view re-reads `enabled:`.
- Backspace `enabled:` is entry length greater than 1 or entry not `'0'`.
- Digit `enabled:` is false only when the key is `.` and the entry already contains `.`.
- The backspace caption is MaterialIcons `\ue14a`.
