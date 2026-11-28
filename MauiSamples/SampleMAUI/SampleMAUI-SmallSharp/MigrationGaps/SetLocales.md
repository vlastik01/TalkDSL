# Migration gap — SetLocales

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/SpeechToTextViewModel.cs:97`
- **Message:** Local declaration uses unsupported C# expression: `IReadOnlyList<Locale> locales = [.. (await textToSpeech.GetLocalesAsync().WaitAsync(token)).Disti...`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setLocales -> [
    | next |
    next := model at: #locales putImmutable: #( 'en-US' 'en-GB' 'de-DE' 'fr-FR' ).
    next := next at: #currentLocale putImmutable: 'en-US'.
    next at: #status putImmutable: 'Locales loaded'
].
```

## Host / emitter notes

- Seed #locales string array without TTS interop.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/SpeechToTextViewModel.cs:97
MAUI type: SetLocales on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

