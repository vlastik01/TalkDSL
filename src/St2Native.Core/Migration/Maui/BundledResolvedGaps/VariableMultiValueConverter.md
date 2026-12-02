# Migration gap — VariableMultiValueConverter

- **Category:** `Other`
- **Source:** `VariableMultiValueConverterPage` MultiBinding All / Any / GreaterThan + BoxView DataTriggers
- **Message:** MultiBinding bool conditions and BoxView colors were stubs.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#setIsAllGroupSwitch1On -> [
    model at: #isAllGroupSwitch1On putImmutable: ((msg at: #value) == true)
].
#setIsAllGroupSwitch2On -> [
    model at: #isAllGroupSwitch2On putImmutable: ((msg at: #value) == true)
].
#setIsAnyGroupSwitch1On -> [
    model at: #isAnyGroupSwitch1On putImmutable: ((msg at: #value) == true)
].
#setIsAnyGroupSwitch2On -> [
    model at: #isAnyGroupSwitch2On putImmutable: ((msg at: #value) == true)
].
#setIsGreaterThanGroupSwitch1On -> [
    model at: #isGreaterThanGroupSwitch1On putImmutable: ((msg at: #value) == true)
].
#setIsGreaterThanGroupSwitch2On -> [
    model at: #isGreaterThanGroupSwitch2On putImmutable: ((msg at: #value) == true)
].
#setIsGreaterThanGroupSwitch3On -> [
    model at: #isGreaterThanGroupSwitch3On putImmutable: ((msg at: #value) == true)
].
#setIsGreaterThanGroupSwitch4On -> [
    model at: #isGreaterThanGroupSwitch4On putImmutable: ((msg at: #value) == true)
].
```

Live view helpers (All / Any / GreaterThan matching the page labels):

```smalltalk
allConditionOn: model [
    ^ ((self isOn: (model at: #isAllGroupSwitch1On))
        and: [ self isOn: (model at: #isAllGroupSwitch2On) ])
].

anyConditionOn: model [
    ^ ((self isOn: (model at: #isAnyGroupSwitch1On))
        or: [ self isOn: (model at: #isAnyGroupSwitch2On) ])
].

greaterThanConditionOn: model [
    | n1 n2 n3 n4 |
    n1 := (self isOn: (model at: #isGreaterThanGroupSwitch1On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    n2 := (self isOn: (model at: #isGreaterThanGroupSwitch2On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    n3 := (self isOn: (model at: #isGreaterThanGroupSwitch3On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    n4 := (self isOn: (model at: #isGreaterThanGroupSwitch4On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    ^ (n1 + n2 + n3 + n4) > 2
].
```

Note: `ifTrue: [ count := count + 1 ]` does not update an outer temp — StBlock copies the env.


## Host / emitter notes

- Prefer explicit All / Any / count>2 helpers over `#( ) addImmutable:` chains in Live samples.
- Interpreter array literals must close at the matching `#(` `)` so `#( ) addImmutable: (x)` is not one array.
- Parser/hoister/emitter may still stamp MultiBinding keys + `variableMultiAll` / `variableMultiAny` / `variableMultiGreaterThan:` on remigrate.
