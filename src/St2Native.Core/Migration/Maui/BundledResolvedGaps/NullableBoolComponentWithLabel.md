# Migration gap — NullableBoolComponentWithLabel

- **Category:** `Other`
- **Source:** Converter sample custom `NullableBoolComponentWithLabel`
- **Message:** No direct widget; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `NullableBoolComponentWithLabel_*` share subject.

## Implemented Smalltalk

MAUI shows bool + caption from `IsStringNotNullOrEmpty`. SmallSharp composes `Label` + `Switch` bound to `#hasText`.

```smalltalk
"In init:"
^ #{
    #labelText -> ''.
    #hasText -> false.
    #status -> ''
}.

"In update:model:"
#setLabelText -> [
    | next empty |
    next := model at: #labelText putImmutable: (msg at: #value).
    empty := ((msg at: #value) asString) == ''.
    next := next at: #hasText putImmutable: (empty ifTrue: [ false ] ifFalse: [ true ]).
    next at: #status putImmutable: ('hasText: ' , ((next at: #hasText) asString))
].

"In view:dispatch:"
add: (HorizontalStack new
    spacing: 8;
    add: (Label new text: 'Value is not null or empty:'; color: '#888888'; yourself);
    add: (Switch new isOn: (model at: #hasText); yourself);
    yourself).
```

## Host / emitter notes

- Replace `[Unsupported MAUI control: NullableBoolComponentWithLabel]` with the stack above.