# Migration gap — ChangeColor

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/IconTintColorBehaviorViewModel.cs:33`
- **Message:** Complex conditional statement: enumerator `MoveNext` / `Reset` cycling tint colors.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`IconTintColorBehaviorPageApp`) via declarative `#changeColor` cycle (`''` → `#FF0000` → `#008000` → `''`). Sibling `ChangeColor_2.md` shares subject. No Platforms/*.st — tint shown as Button `backgroundColor:`.

## Implemented Smalltalk

MAUI `ChangeColorCommand` cycles `Colors.Red` → `Green` → `null` with an enumerator. SmallSharp stores hex (or empty) in `#toggleableIconTintColor` and advances with `match:`.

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

"In view:dispatch: (ImageButton → Button stand-in)"
onTap: [ dispatch value: #changeColor ];
backgroundColor: (((model at: #toggleableIconTintColor) asString) == '' ifTrue: [ '#9E9E9E' ] ifFalse: [ model at: #toggleableIconTintColor ]);
```

## Host / emitter notes

- Prefer MVU color strings + Button/Image `backgroundColor:` / `foregroundColor:` over IconTintColorBehavior Platforms/*.st.
- Optional later: real image tint via platform interop; keep the cycle in `update:model:`.

## Platforms / interop

None for this command. Do not add Platforms/*.st for tint cycling.
