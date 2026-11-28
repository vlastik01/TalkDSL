# Migration gap — WebView

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/Pages/CreditsPage.xaml:10`
- **Message:** MAUI control <WebView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

Show bound URL or HTML source as scrollable text until a native web host ships.

```smalltalk
"In init — CreditsPageApp"
^ #{
    #webSource -> 'https://learn.microsoft.com/dotnet/maui'.
    #status -> ''
}.

"In update:model:"
#todoGap -> [ model ].

"In view:dispatch:"
^ ScrollView new
    add: (VerticalStack new
        spacing: 8;
        padding: 12;
        add: (Label new text: 'Web content (MVP text stand-in)'; fontSize: 12; color: '#888888'; yourself);
        add: (Label new text: (model at: #webSource) asString; fontSize: 11; color: '#1C1C1E'; yourself);
        yourself).
```


## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/Pages/CreditsPage.xaml:10
MAUI type: WebView on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

