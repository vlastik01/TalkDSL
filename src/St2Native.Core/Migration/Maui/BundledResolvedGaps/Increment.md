# Migration gap — Increment

- **Category:** `Other`
- **Source:** `BadgeViewModel` increment (`count++` / `badge.SetCount`)
- **Message:** Unsupported C# increment statement.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Track `#badgeCount` in `init`. `Increment` maps to `#increment` in `update:model:`.

```smalltalk
"In init:"
^ #{ #badgeCount -> 0. #status -> '' }.

"In update:model:"
#increment -> [
    | next n |
    n := (model at: #badgeCount) + 1.
    next := model at: #badgeCount putImmutable: n.
    next at: #status putImmutable: ('Badge count: ' , n asString)
].

"In view:dispatch:"
onTap: [ dispatch value: #increment ].
```

## Host / emitter notes

- App-icon badge native API is platform-specific; MVU count is sufficient for sample UI.
- Pair with `#decrement` and guard `count > 0`.