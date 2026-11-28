# Migration gap — NuGet_CommunityToolkit_Maui_Markup

- **Category:** `NuGet`
- **Source:** See SampleMAUI `MigrationGaps/NuGet_CommunityToolkit_Maui_Markup.md`
- **Message:** External package not auto-migrated
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#callMarkup -> [
    model at: #status putImmutable: 'CommunityToolkit.Maui.Markup not wired — use declarative widget props in view:dispatch:'
].
```

## Host / emitter notes

- Use declarative widget props, not full NuGet.
