# Migration gap — ActivityIndicator

- **Category:** `Other`
- **Source:** MAUI `ActivityIndicator`
- **Message:** No first-class spinner widget in MVP.
- **Status:** Resolved (bundled SmallSharp catalog + `SmallSharpMvuEmitter` Label composition).

## Implemented Smalltalk

MAUI `ActivityIndicator` (`IsRunning` / `IsVisible`) → busy `Label` with `opacity:` driven from model (or literal when unbound). Emitter emits this automatically; this entry demotes ActivityIndicator gaps for other projects.

```smalltalk
"In update:model: (keep busy flag)"
#setIsBusy -> [
    model at: #isBusy putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Label new
    text: 'Busy…';
    alignment: #center;
    fontSize: 14;
    color: '#666666';
    opacity: ((model at: #isBusy) ifTrue: [ 1.0 ] ifFalse: [ 0.0 ]);
    yourself);
```

## Host / emitter notes

- Prefer declarative Label opacity over a custom spinner host until Progress/ActivityIndicator exists.
- Do not add Platforms/*.st for busy chrome.
