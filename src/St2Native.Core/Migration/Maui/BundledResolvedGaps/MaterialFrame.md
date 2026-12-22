# Migration gap — MaterialFrame

- **Category:** `Other`
- **Source:** Sharpnado `MaterialFrame`
- **Message:** MAUI control `<MaterialFrame>` does not have a direct built-in TalkDSL widget.
- **Status:** Resolved (bundled TalkDSL catalog + alias to `Frame`). Sibling `MaterialFrame_*` gaps share subject.

## Implemented Smalltalk

Sharpnado `MaterialFrame` is a `Frame`. TalkDSL emits `Card`.

```smalltalk
add: (Card new
    padding: 0;
    add: (Image new source: (item at: #imageUrl) asString; aspect: #fill; yourself);
    yourself).
```

## Host / emitter notes

- Alias `MaterialFrame` → `Frame` in `KnownControlAliases`.
