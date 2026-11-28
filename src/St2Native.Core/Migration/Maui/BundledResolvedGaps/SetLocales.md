# Migration gap — SetLocales

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/SetLocales.md`
- **Message:** GetLocalesAsync locale list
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
