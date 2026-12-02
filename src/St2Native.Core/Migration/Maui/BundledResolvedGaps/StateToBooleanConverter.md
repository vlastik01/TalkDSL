# Migration gap — StateToBooleanConverter

- **Category:** `Other`
- **Source:** `StateToBooleanConverterPage` Label Text + `StateToBooleanConverter` (`StateToCompare=Success`)
- **Message:** One-way LayoutState → bool; StringFormat shows Success true/false.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#changeLayout -> [
    | state |
    state := (model at: #layoutState) asString.
    state := (state == 'Success') ifTrue: [ 'None' ] ifFalse: [ 'Success' ].
    model at: #layoutState putImmutable: state
].

add: (Label new
    text: ('The supplied value of LayoutState is Success: ' , ((((model at: #layoutState) asString) isEqualTo: 'Success') asString));
    yourself).
```

## Host / emitter notes

- Emitter maps `Converter={StaticResource StateToBooleanConverter}` (+ optional StringFormat) to `isEqualTo:` vs `StateToCompare` (default `Success`).
- Init `#layoutState` from enum default (`None`).
- Catalog `ChangeLayout` fills the toggle branch when VM switch is unsupported.
