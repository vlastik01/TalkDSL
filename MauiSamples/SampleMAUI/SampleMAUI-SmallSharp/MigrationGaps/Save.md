# Migration gap — Save

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:84`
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
    log := summary, ' — save requested', '
', (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: summary
].
```

## Host / emitter notes

- FileSaver / permissions / `GetImageStream` are platform gaps; MVU logs intent.
- Pair with bundled `Picker.md` for `#selectedOutputOption`.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/Save.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
