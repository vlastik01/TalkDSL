# Migration gap — Save

- **Category:** `Other`
- **Source:** `DrawingViewViewModel.Save` (`ImageLineOptions` ternary from `SelectedOutputOption`)
- **Message:** Unsupported local options expression.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #selectedOutputOption -> 'Lines'.
    #logs -> ''.
    #status -> ''
}.

"In update:model:"
#save -> [
    | opt summary next log |
    opt := model at: #selectedOutputOption.
    summary := (opt asString = 'Lines')
        ifTrue: [ 'Save: JustLines' ]
        ifFalse: [ 'Save: All' ].
    log := summary, ' — save requested', String crlf, (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: summary
].
```

## Host / emitter notes

- FileSaver / permissions / `GetImageStream` are platform gaps; MVU logs intent.
- Pair with bundled `Picker.md` for `#selectedOutputOption`.