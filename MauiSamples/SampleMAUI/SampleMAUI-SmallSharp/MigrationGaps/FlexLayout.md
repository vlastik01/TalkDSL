# Migration gap — FlexLayout

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/CameraView/CameraViewPage.xaml:68`
- **Message:** MAUI control <FlexLayout> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling FlexLayout_* share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
"In view:dispatch: replace FlexLayout with:"
HorizontalStack new
    spacing: 8;
    add: (... children ...);
    yourself
```

## Host / emitter notes

- Compose HorizontalStack/VerticalStack; no Platforms/*.st.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/CameraView/CameraViewPage.xaml:68
MAUI type: FlexLayout on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

