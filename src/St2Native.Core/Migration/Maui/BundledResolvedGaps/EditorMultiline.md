# Migration gap — EditorMultiline

- **Category:** `Input`
- **Source:** MAUI `<Editor>`
- **Message:** Migrated as a single-line TextField; tall surfaces centered the caret vertically instead of starting on the first line.
- **Status:** Resolved (bundled TalkDSL catalog + Live/desktop host).

## Implemented Smalltalk

```smalltalk
^ TextField new
    multiline: true;
    placeholder: 'Type as many lines as you like.';
    yourself
```

## Host / emitter notes

`TalkDSLMvuEmitter` emits `multiline: true` for MAUI `Editor`. Live and the desktop emitter set `AcceptsReturn`, wrap text, and `VerticalContentAlignment = Top` so typing begins on the first line (Entry stays vertically centered).
