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
    ((model at: #isDownloadingImage) == true) ifTrue: [ ^ model ].
    (((model at: #dotNetBotImageByteArray) asString) = '') ifFalse: [ ^ model ].
    next := model at: #isDownloadingImage putImmutable: true.
    "Wrap completions in #sampleMsg so AppShellApp forwards into this sample."
    next withCmd: ((Http getBytes: 'https://user-images.githubusercontent.com/13558917/137551073-ac8958bf-83e3-4ae3-8623-4db6dce49d02.png')
        toCmdKey: #downloadDotNetBotImage
        onSuccess: [ :body | #{ #type -> #sampleMsg. #msg -> #{ #type -> #downloadDotNetBotImageLoaded. #payload -> body } } ]
        onError: [ :err | #{ #type -> #sampleMsg. #msg -> #{ #type -> #downloadDotNetBotImageFailed. #error -> err } } ])
].
#downloadDotNetBotImageLoaded -> [
    | next |
    next := model at: #isDownloadingImage putImmutable: false.
    next := next at: #dotNetBotImageByteArray putImmutable: ('data:image/png;base64,' , (msg at: #payload) asString).
    next at: #labelText putImmutable: 'The above image was downloaded as a byte[]'
].
#downloadDotNetBotImageFailed -> [
    | next |
    next := model at: #isDownloadingImage putImmutable: false.
    next at: #status putImmutable: ('Download failed: ' , (msg at: #error) asString)
].
```

## Host / emitter notes

- `Http getBytes:` returns Base64 (MAUI `GetByteArrayAsync` stand-in).
- Image `source:` binds `#dotNetBotImageByteArray` as a `data:image/png;base64,...` URI (ByteArrayToImageSourceConverter).
- Live / desktop hosts decode data-URI sources into bitmaps.
- AppShell must forward `#sampleMsg` HTTP completions into the sample `update:model:`.
