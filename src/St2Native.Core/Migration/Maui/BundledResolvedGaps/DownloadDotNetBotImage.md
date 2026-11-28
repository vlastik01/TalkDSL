# Migration gap — DownloadDotNetBotImage

- **Category:** `Other`
- **Source:** `ByteArrayToImageSourceConverterViewModel`
- **Message:** Unsupported `TimeSpan`, `Task.Delay`, `HttpClient.GetByteArrayAsync`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling gaps share subject.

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

## Host / emitter notes

- Show `ActivityIndicator` / opacity from `#isDownloadingImage`; static `Image` until byte[] host exists.
- Optional later: `Cmd httpGet:` + `#dotNetBotImageByteArray`.