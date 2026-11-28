# Migration gap — DownloadDotNetBotImage

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/ByteArrayToImageSourceConverterViewModel.cs:39`
- **Message:** Local declaration uses unsupported C# expression: `var maximumDownloadTime = TimeSpan.FromSeconds(5);`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: DownloadDotNetBotImage"
"Local declaration uses unsupported C# expression: `var maximumDownloadTime = TimeSpan.FromSeconds(5);`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#downloadDotNetBotImage -> [
    | next |
    next := model at: #isDownloadingImage putImmutable: true.
    next := next at: #labelText putImmutable: 'The above image was downloaded as a byte[]'.
    next at: #status putImmutable: 'Download started (byte[] stub — no HttpClient in MVP)'
].
```

