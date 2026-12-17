# TalkDSL — code-only C# reflection page (`ClassHierarchy`)

- **Category:** `CodeOnlyPage` / `Reflection`
- **Status:** Resolved (migrator extractor + pure MVU emitter).
- **Host:** Live (Avalonia), Android (Compose), iOS (SwiftUI), and C# Desktop render the full indented inheritance tree (`VerticalStack equalChildren: true` + `WrapStack` legend + `Card` `ListSurface` + `ScrollView` + `inject:into:` rows).

## Why

MAUI's `ClassHierarchy` sample has no `.xaml` `ContentPage`; its sole page (`ClassHierarchyPage.cs`) builds the UI in C# and reflects over `typeof(View).GetTypeInfo().Assembly.ExportedTypes` (`Microsoft.Maui.Controls`) at runtime. Because TalkDSL targets Native AOT (zero runtime reflection), `MauiClassHierarchyExtractor` reads `Microsoft.Maui.Controls.dll` PE metadata at migration time and emits the alphabetically sorted DFS hierarchy directly into `hierarchyEntries` as pure TalkDSL data.

## Implemented Smalltalk

```smalltalk
ClassHierarchyApp >> typeListView: entries [
    <protocol: 'mvu'>
    ^ entries inject: (VerticalStack new padding: '20,16'; spacing: 6; yourself) into: [ :stack :entry |
        stack add: (self typeRow: entry); yourself
    ]
]

ClassHierarchyApp >> typeRow: entry [
    <protocol: 'mvu'>
    | name level isAbstract indent |
    name := (entry at: 1) asString.
    level := entry at: 2.
    isAbstract := (entry at: 3) == true.
    indent := ((level * 20) asString) , ',0,0,0'.
    ^ Label new
        text: name;
        fontSize: 15;
        margin: indent;
        fontFamily: (isAbstract ifTrue: [ 'InterSemiBold' ] ifFalse: [ 'InterRegular' ]);
        color: (isAbstract ifTrue: [ '{AppThemeBinding Light=#512BD4, Dark=#A893FF}' ] ifFalse: [ '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}' ]);
        yourself
]
```

## Remigrate contract

- `MauiClassHierarchyExtractor.TryDetect` detects code-only C# reflection `ContentPage`s (`ExportedTypes` + `ClassAndSubclasses` / `AddItemToStackLayout` / `IsDerivedDirectlyFrom`).
- `MauiProjectScanner` attaches `CodeOnlyClassHierarchy` when no XAML pages exist.
- `TalkDSLMvuEmitter.EmitCodeOnlyClassHierarchy` emits `ClassHierarchyApp` using the project's `Resources/Styles/Colors.xaml` theme tokens (`{AppThemeBinding Light=…, Dark=…}`) and bundled `Inter*` fonts.
- `CSharpTranspiler` lowers `inject:into:` to `TalkDSLRuntime.InjectInto` for C# / C# Desktop parity alongside `SmalltalkInterpreter`, `KotlinEmitter`, and `SwiftEmitter`.
