# Migration gap — VariableMultiValueConverter

- **Category:** `Other`
- **Source:** `VariableMultiValueConverterPage` MultiBinding All / Any / GreaterThan + BoxView DataTriggers
- **Message:** MultiBinding bool conditions and BoxView colors were stubs.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
| allOk |
allOk := (((#( ) addImmutable: (model at: #isAllGroupSwitch1On)) addImmutable: (model at: #isAllGroupSwitch2On)) variableMultiAll).
add: (Spacer new
    backgroundColor: (allOk ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]);
    yourself).
add: (Label new text: allOk asString; yourself).
```

## Host / emitter notes

- Interpreter: `variableMultiAll` / `variableMultiAny` / `variableMultiGreaterThan:`.
- Parser stamps MultiBinding keys + ConditionType from StaticResource key heuristics (`AllTrueConverter`, …).
- Hoister copies VariableMulti DataTriggers onto BoxView; emitter sets `backgroundColor:` and Label `asString`.
