# Migration gap — ChangeColor

- **Category:** `Other`
- **Source:** IconTint / tint-cycle ViewModels (`ChangeColorCommand`)
- **Message:** Unsupported enumerator `MoveNext` / `Reset` / `Current` for cycling tint colors.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ChangeColor_*` gaps share subject.

## Implemented Smalltalk

MAUI cycles Red → Green → null via an enumerator. SmallSharp stores hex (or empty) and advances with `match:` — no Platforms/*.st.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#changeColor -> [
    | next current color label |
    current := (model at: #toggleableIconTintColor) asString.
    color := current match: #{
        '' -> [ '#FF0000' ].
        '#FF0000' -> [ '#008000' ].
        '#008000' -> [ '' ].
        'Red' -> [ '#008000' ].
        'Green' -> [ '' ].
        #_ -> [ '#FF0000' ]
    }.
    label := (color == '') ifTrue: [ 'Tint cleared' ] ifFalse: [ 'Tint ' , color ].
    next := model at: #toggleableIconTintColor putImmutable: color.
    next at: #status putImmutable: label
].
```

## Host / emitter notes

- Prefer declarative color props (`backgroundColor:` / `foregroundColor:`) over IconTintColorBehavior hosts.
- Wire `onTap: [ dispatch value: #changeColor ]` on the control that had `ChangeColorCommand`.
