# Migration gap — EmailValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/EmailValidationBehaviorPage.xaml:31`
- **Message:** Custom Behavior 'EmailValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_EmailValidationBehavior.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/EmailValidationBehavior.md`; apply in Shared `CommunityToolkitMauiSample.st` — `EmailValidationBehaviorPageApp` (`#behavior_EmailValidationBehavior`)). Sibling `EmailValidationBehavior_*` gaps share subject.

## Implemented Smalltalk

Validate on `TextField` `onChange:` — simple email heuristic (`@` + `.` after `@`).

```smalltalk
"In init — EmailValidationBehaviorPageApp"
#emailText -> ''.
#isValid -> false.

EmailValidationBehaviorPageApp >> applyEmailValidation: model [
    | text valid tint |
    text := (model at: #emailText) asString.
    valid := (text includesSubstring: '@')
        ifTrue: [ ((text indexOf: '@') < (text size)) and: [ text includesSubstring: '.' ] ]
        ifFalse: [ false ].
    tint := valid ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ].
    ^ model
        at: #isValid putImmutable: valid
        at: #status putImmutable: (valid ifTrue: [ 'Valid email' ] ifFalse: [ 'Invalid Email' ]).
]

"In update:model:"
#behavior_EmailValidationBehavior -> [
    | next |
    next := model at: #emailText putImmutable: (msg at: #value) asString.
    self applyEmailValidation: next
].

"In view:dispatch:"
add: (TextField new
    placeholder: 'Email';
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_EmailValidationBehavior. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/EmailValidationBehavior.md` when remigrating other projects.
