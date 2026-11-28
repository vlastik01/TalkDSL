# Migration gap — NuGet_CommunityToolkit_Maui_Markup

- **Category:** `NuGet`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/CommunityToolkit.Maui.Sample.csproj`
- **Message:** External NuGet package 'CommunityToolkit.Maui.Markup' is not automatically migrated.
- **Summary:** Expose needed APIs via smallsharp.interop.json / CSharpNativeAotLib or port to SmallSharp.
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

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (NuGet).
Source: Maui/samples/CommunityToolkit.Maui.Sample/CommunityToolkit.Maui.Sample.csproj
MAUI type: CommunityToolkit.Maui.Markup on <App>
Suggested message: #callMarkup
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

