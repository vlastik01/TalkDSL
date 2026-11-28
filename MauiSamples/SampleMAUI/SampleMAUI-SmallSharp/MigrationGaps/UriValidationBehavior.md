# Migration gap — UriValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/UriValidationBehaviorPage.xaml:33`
- **Message:** Hoisted stub `#behavior_UriValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `UriValidationBehavior_*` share subject.

## Implemented Smalltalk

On text change, set `#isValidUri` from a simple absolute-URI check (`://` in text); tint `TextField` `foregroundColor:` like other validation behaviors.

```smalltalk
"In update:model:"
#behavior_UriValidationBehavior -> [
    | text valid next |
    text := (msg at: #value) asString.
    valid := (text includesSubstring: '://') or: [ text beginsWith: 'http' ].
    next := model at: #uriText putImmutable: text.
    next := next at: #isValidUri putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Valid URI' ] ifFalse: [ 'Invalid URI' ])
].

"In view:dispatch:"
| tint |
tint := ((model at: #isValidUri) == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ].
add: (TextField new
    text: (model at: #uriText) asString;
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_UriValidationBehavior. #value -> val } ];
    yourself).
```

## Host / emitter notes

- MVP uses substring check; refine per `UriKind` (Absolute/Relative) with separate fields if needed.
- Prefer declarative tint over Platforms/*.st.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/UriValidationBehavior.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
