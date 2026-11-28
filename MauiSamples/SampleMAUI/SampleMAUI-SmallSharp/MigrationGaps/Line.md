# Migration gap — Line

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/ImageSources/GravatarImageSourcePage.xaml:65`
- **Message:** MAUI control <Line> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

MAUI horizontal/vertical `Line` → thin `Spacer` or `Card` rule (1–2 pt) with stroke color.

```smalltalk
"In view:dispatch: (replaces [Unsupported MAUI control: Line])"
add: (Spacer new
    height: 1;
    minLength: 1;
    alignment: #stretch;
    backgroundColor: '#CCCCCC';
    yourself).
```


## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/Pages/ImageSources/GravatarImageSourcePage.xaml:65
MAUI type: Line on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

