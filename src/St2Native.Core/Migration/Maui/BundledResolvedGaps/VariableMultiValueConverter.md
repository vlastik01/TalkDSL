# Migration gap — VariableMultiValueConverter

- **Category:** `Other`
- **Source:** `VariableMultiValueConverterPage` MultiBinding All / Any / GreaterThan + BoxView DataTriggers
- **Message:** MultiBinding bool conditions and BoxView colors were stubs.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
| allOk anyOk gtOk allVals anyVals gtVals |
allVals := (#( ) addImmutable: (model at: #isAllGroupSwitch1On)) addImmutable: (model at: #isAllGroupSwitch2On).
anyVals := (#( ) addImmutable: (model at: #isAnyGroupSwitch1On)) addImmutable: (model at: #isAnyGroupSwitch2On).
gtVals := (((#( ) addImmutable: (model at: #isGreaterThanGroupSwitch1On))
    addImmutable: (model at: #isGreaterThanGroupSwitch2On))
    addImmutable: (model at: #isGreaterThanGroupSwitch3On))
    addImmutable: (model at: #isGreaterThanGroupSwitch4On).
allOk := allVals variableMultiAll.
anyOk := anyVals variableMultiAny.
gtOk := gtVals variableMultiGreaterThan: 2.
```

## Host / emitter notes

- Interpreter: `variableMultiAll` / `variableMultiAny` / `variableMultiGreaterThan:`.
- Array literals must close at the matching `#(` `)` — `#( ) addImmutable: (model at: #x)` must not be treated as one array because the arg ends with `)`.
- Parser stamps MultiBinding keys + ConditionType from StaticResource key heuristics (`AllTrueConverter`, …).
- Hoister copies VariableMulti DataTriggers onto BoxView; emitter sets `backgroundColor:` and Label `asString`.
- Keep GreaterThan chaining paren-balanced — an extra `(` blanks the Live view.
