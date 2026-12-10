# Migration gap — LifeBoard

- **Category:** `HandlerOrControl`
- **Source:** Game of Life sample `AbsoluteLayout` culture plate (`GameCell` views from code-behind)
- **Message:** MAUI AbsoluteLayout + Conway tick → first-class TalkDSL `LifeBoard` (Live Avalonia + Android Compose + remigrate emitter).
- **Status:** Resolved (bundled TalkDSL catalog + Live host + desktop stub + Kotlin host).

## Implemented Smalltalk

```smalltalk
#runButtonClicked -> [
    | running next |
    running := (model at: #isRunning) == true.
    running ifTrue: [
        next := model at: #isRunning putImmutable: false.
        ^ next at: #runLabel putImmutable: 'Run!'
    ].
    next := model at: #isRunning putImmutable: true.
    next at: #runLabel putImmutable: 'Pause'
].
#lifeStopped -> [
    | next |
    next := model at: #isRunning putImmutable: false.
    next at: #runLabel putImmutable: 'Run!'
].
#clearButtonClicked -> [
    | next gen |
    gen := ((model at: #boardGeneration) asString asInteger) + 1.
    next := model at: #boardGeneration putImmutable: gen.
    next := next at: #isRunning putImmutable: false.
    next at: #runLabel putImmutable: 'Run!'
].
#aboutButtonClicked -> [
    model at: #isAboutOpen putImmutable: true
].
#closeAbout -> [
    model at: #isAboutOpen putImmutable: false
].
```

## Host / emitter notes

- XAML `<AbsoluteLayout x:Name="absoluteLayout">` under GameOfLife → `TalkDSLMvuEmitter.EmitLifeBoard`.
- `LifeBoard new` + `boardKey:` / `boardGeneration:` / `isRunning:` / `tickMs:` / `liveColor:` / `deadColor:` / `onStopped:` (no fixed `height:` — plate fills the `*` row).
- MainPage `RowDefinitions="Auto,*,Auto,Auto"` → `VerticalStack equalChildren:` with `rowWeight: 0` (Auto) / `rowWeight: 1` (`*`).
- Live: `MainWindow` `case "LifeBoard"` retains cells across MVU; SizeChanged mirrors MAUI MaxCellSize/MaxCellCount; tap toggles; timer advances Conway rules; extinction → `#lifeStopped`.
- Run! button text remaps to `(model at: #runLabel)` while `HasLifeBoard`.
- Desktop emitter: static seeded plate chrome.
- KotlinAndroidEmitter: `TalkDSLLifeBoard` interactive Compose grid.
- About modal: hand-tuned `ModalLayer` + `#isAboutOpen` (PushModalAsync is not declarative).

## Contract

`MauiBehaviorRemigrateContracts` subject `LifeBoard`.
