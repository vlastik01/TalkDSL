# Migration gap — CreditsExecute

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/CreditsExecute.md`
- **Message:** Unsupported await NavigateTo(PageType.Credits)
- **Status:** Resolved (bundled SmallSharp catalog). Device-test runners share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#credits -> [
    model at: #status putImmutable: 'NavigateTo Credits (use #CreditsPageApp entry for full page)'
].
```

## Host / emitter notes

- Prefer `#credits` MVU + `#status`; drill-in via `Projects.st` `#entryClass` → `#CreditsPageApp`.
