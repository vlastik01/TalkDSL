# Migration gap — Path

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewImagesPage.xaml:194`
- **Message:** MAUI control <Path> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

MAUI `Path` icon chrome → small rounded `Card` + glyph `Label` until vector paths exist.

```smalltalk
"In view:dispatch: (replaces [Unsupported MAUI control: Path])"
add: (Card new
    width: 24;
    height: 24;
    cornerRadius: 12;
    backgroundColor: '#E3F2FD';
    padding: 4;
    add: (Label new text: '◎'; alignment: #center; fontSize: 12; color: '#1565C0'; yourself);
    yourself).
```


## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewImagesPage.xaml:194
MAUI type: Path on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

