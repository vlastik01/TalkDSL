# Migration gap — TouchBehavior

- **Category:** `Behavior`
- **Source:** CommunityToolkit `TouchBehavior` on layouts
- **Message:** Hoisted stub `#behavior_TouchBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `TouchBehavior_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#behavior_TouchBehavior -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].
#increaseTouchCount -> [
    model at: #touchCount putImmutable: ((model at: #touchCount) + 1)
].

"In view:dispatch:"
"onTap: [ dispatch value: #behavior_TouchBehavior ] on the attached HorizontalStack/Card."
```

## Host / emitter notes

- Prefer widget `onTap:` / `onLongPress:` (if available) over custom touch handlers.
- Map pressed-state visuals to `backgroundColor:` / `animateOnTap:` declarative props.