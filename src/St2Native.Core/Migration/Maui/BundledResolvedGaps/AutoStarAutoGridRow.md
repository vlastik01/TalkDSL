# Migration gap — AutoStarAutoGridRow

- **Category:** `Layout`
- **Source:** `Grid ColumnDefinitions="Auto,*,Auto"`
- **Message:** List rows flattened to a left-packed HorizontalStack; trailing chevrons sat next to the title instead of the trailing edge.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
"MAUI Auto,*,Auto → DockPanel. Dock Autos first; star column fills last."
^ DockPanel new
    spacing: 14;
    add: (avatar dock: #left; yourself);
    add: (chevron dock: #right; yourself);
    add: (titleStack yourself);
    yourself
```

## Host / emitter notes

`TalkDSLMvuEmitter.EmitGridAsStacks` detects a single star column with Auto (or absolute) side tracks and emits `DockPanel` with `dock: #left` / `dock: #right`. A packed `HorizontalStack` is wrong for this pattern. Live `DockPanel` already stretches the fill child.
