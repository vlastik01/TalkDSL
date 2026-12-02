# Migration gap — DownloadDotNetBotImage

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/ByteArrayToImageSourceConverterViewModel.cs:39`
- **Message:** Local declaration uses unsupported C# expression: `var maximumDownloadTime = TimeSpan.FromSeconds(5);`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** `Http getBytes:` downloads the .NET bot image as Base64; Image binds `#dotNetBotImageByteArray` as a data URI.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: DownloadDotNetBotImage"
"Local declaration uses unsupported C# expression: `var maximumDownloadTime = TimeSpan.FromSeconds(5);`"
^ model
```

## Host / emitter notes

`Http getBytes:` + data-URI Image source (Live / desktop decode `data:image/...;base64,...`). AppShell forwards `#sampleMsg` completions.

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
