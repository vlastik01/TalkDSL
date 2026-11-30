# Migration gap — SelectAllTextBehavior

- **Category:** `Behavior`
- **Source:** MAUI `SelectAllTextBehavior` on `Entry` / `Editor`
- **Status:** Resolved — Live/Desktop `TextField selectAllOnFocus: true` (deferred `SelectAll` after focus/click).

## Implemented Smalltalk

```smalltalk
TextField new text: url; selectAllOnFocus: true; yourself.
TextField new text: lorem; multiline: true; selectAllOnFocus: true; yourself.
```

## Host / emitter notes

- Host posts `SelectAll` at `DispatcherPriority.Input` so click caret does not clear selection.
- `multiline:` → `AcceptsReturn` + wrap (Editor sample).
