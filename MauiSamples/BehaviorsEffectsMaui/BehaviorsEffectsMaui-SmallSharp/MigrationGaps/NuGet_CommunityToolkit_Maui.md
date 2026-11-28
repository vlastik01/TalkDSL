# Migration gap — NuGet:CommunityToolkit.Maui

- **Category:** `NuGet`
- **Source:** `BehaviorsEffectsMaui.csproj`
- **Message:** External NuGet package 'CommunityToolkit.Maui' is not automatically migrated.
- **Summary:** Expose needed APIs via smallsharp.interop.json / CSharpNativeAotLib or port to SmallSharp.

## Suggested Smalltalk

```smalltalk
"External package CommunityToolkit.Maui — call via Cmd/Task after interop wiring."
#callMaui -> [
    "TODO: dispatch after native/interop returns"
    model at: #status putImmutable: 'CommunityToolkit.Maui not wired yet.'
].
```

## Host / emitter notes

Package 'CommunityToolkit.Maui' is not migrated. Port needed APIs into smallsharp.interop.json / CSharpNativeAotLib, then call them from update: via Cmd/Task.

## Interop / Platforms sketch

```
{
  "nativeLibraries": [
    {
      "id": "CommunityToolkit.Maui",
      "note": "Expose only the APIs this app needs via CSharpNativeAotLib or Platforms/*.st"
    }
  ]
}
```

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (NuGet).
Source: BehaviorsEffectsMaui.csproj
MAUI type: CommunityToolkit.Maui on <App>
Suggested message: #callMaui
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

