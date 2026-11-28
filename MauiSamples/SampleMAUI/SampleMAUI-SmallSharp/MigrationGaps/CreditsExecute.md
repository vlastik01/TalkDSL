# Migration gap — CreditsExecute

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/HomeViewModel.cs:87`
- **Message:** Unsupported await expression: `await _navigation.NavigateTo(PageType.Credits);`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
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

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/HomeViewModel.cs:87
MAUI type: CreditsExecute on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

