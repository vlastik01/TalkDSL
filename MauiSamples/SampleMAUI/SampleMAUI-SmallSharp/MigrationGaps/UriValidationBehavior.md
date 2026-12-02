# Migration gap — UriValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/UriValidationBehaviorPage.xaml:33`
- **Message:** Hoisted stub `#behavior_UriValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `UriValidationBehavior_*` share subject.

## Implemented Smalltalk

On text change, validate with `isValidUriKind:` (MAUI `Uri.IsWellFormedUriString` + `UriKind`); tint `TextField` `foregroundColor:` green/red.

```smalltalk
"In update:model:"
#behavior_UriValidationBehavior -> [
    | text kind valid next |
    text := ((msg at: #value) asString) trimmed.
    kind := (msg at: #kind).
    kind := ((kind == nil) ifTrue: [ 'Absolute' ] ifFalse: [ kind asString ]).
    (kind size = 0) ifTrue: [ kind := 'Absolute' ].
    valid := text isValidUriKind: kind.
    next := model at: #uriText putImmutable: text.
    next := next at: #uriKind putImmutable: kind.
    next := next at: #isValidUri putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Valid URI' ] ifFalse: [ 'Invalid URI' ])
].

"In view:dispatch:"
| tint |
tint := ((model at: #isValidUri) == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ].
add: (TextField new
    text: (model at: #uriText) asString;
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_UriValidationBehavior. #kind -> 'Absolute'. #value -> val } ];
    yourself).
```

## Host / emitter notes

- Interpreter: `String>>isValidUriKind:` → `Uri.IsWellFormedUriString` for Absolute / Relative / RelativeOrAbsolute.
- Prefer declarative tint over Platforms/*.st.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/UriValidationBehavior.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
