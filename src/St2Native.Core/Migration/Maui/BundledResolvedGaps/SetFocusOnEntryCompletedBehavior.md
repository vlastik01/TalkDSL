# Migration gap — SetFocusOnEntryCompletedBehavior

- **Category:** `Behavior`
- **Source:** MAUI `SetFocusOnEntryCompletedBehavior.NextElement` on `Entry`
- **Status:** Resolved — Live `TextField nextFocusKey:` + `focusKey:` on Enter/Return.

## Implemented Smalltalk

```smalltalk
TextField new focusKey: #entry1; nextFocusKey: #entry2; yourself.
TextField new focusKey: #entry2; nextFocusKey: #entry3; yourself.
TextField new focusKey: #entry3; nextFocusKey: #entry4; yourself.
TextField new focusKey: #entry4; yourself.  "last — no next"
```

## Host / emitter notes

- Host maps `focusKey:` → TextBox registry; Enter focuses `nextFocusKey:` target (MAUI Completed + NextElement).
