# Migration gap — OnCsharpBindingPopup

- **Category:** `Other`
- **Source:** `PopupsViewModel` C# binding popup (`Dictionary<string, object>` query attributes)
- **Message:** Unsupported local dictionary initializer.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Store query attributes in the model as a Smalltalk dictionary; pass through on show.

```smalltalk
"In init:"
^ #{
    #csharpPopupTitle -> 'Title from MVU'.
    #csharpPopupMessage -> ''.
    #status -> ''
}.

"In update:model:"
#csharpBindingPopup -> [
    model at: #status putImmutable: 'csharpBindingPopup fired'
].
```

## Host / emitter notes

- `#{ #title -> ... }` replaces `Dictionary<string, object>`.
- Native `ShowPopupAsync` stays a platform stub; MVU records the intent.