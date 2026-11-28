# Migration gap — WebView

- **Category:** `Other`
- **Source:** MAUI `WebView` (`Source` URI / HTML)
- **Message:** No first-class WebView widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `WebView_*` share subject.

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

- Real browsing via Platforms/*.st / interop later; samples use `#webSource` string.
- Optional emitter: WebView → ScrollView + source Label.