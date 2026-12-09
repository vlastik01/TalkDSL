# Migration gap — NuGet:Xamarin.Google.Android.Play.Age.Signals

- **Category:** `NuGet`
- **Source:** `AgeSignals.csproj`
- **Message:** External NuGet package 'Xamarin.Google.Android.Play.Age.Signals' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog + Shared `#callSignals` fake VERIFIED path).

## Implemented Smalltalk

Live / desktop (and MAUI `UseFakeForTesting = true`) use a FakeAgeSignalsManager-equivalent
**VERIFIED adult (18+)** result — no Play Store NuGet required for the sample UI.

```smalltalk
#checkAgeClicked -> [
    | next |
    next := model.
    next := next at: #verifying putImmutable: true.
    next := next at: #resultVisible putImmutable: false.
    next := next at: #status putImmutable: 'Verifying…'.
    next withCmd: (Cmd delay: 120 key: #ageSignals msg: #callSignals)
].
#callSignals -> [
    | next minAge |
    minAge := (model at: #minimumAge) asNumber asInteger.
    next := model.
    next := next at: #verifying putImmutable: false.
    next := next at: #resultVisible putImmutable: true.
    next := next at: #resultBorderState putImmutable: #Success.
    next := next at: #resultTitle putImmutable: 'Age verification successful'.
    next := next at: #resultMessage putImmutable: ('The user''s age range meets the minimum age of ' , minAge asString , '.').
    next := next at: #detailVisible putImmutable: false.
    next := next at: #detailMessage putImmutable: ''.
    next := next at: #rangeVisible putImmutable: true.
    next := next at: #minAgeText putImmutable: '18'.
    next := next at: #maxAgeText putImmutable: '∞'.
    next := next at: #methodText putImmutable: 'GooglePlay'.
    next := next at: #userStatusVisible putImmutable: true.
    next := next at: #userStatusText putImmutable: 'VERIFIED'.
    next := next at: #status putImmutable: 'Play Age Signals (fake): VERIFIED 18+'.
    next
].
```

## Host / emitter notes

- Prefer this declarative MVU result path over binding the full `Xamarin.Google.Android.Play.Age.Signals` package into Live.
- Subject must stay `NuGet:Xamarin.Google.Android.Play.Age.Signals` so `MatchesResolved` demotes the migrate diagnostic.
- Real Play Store calls belong in `Platforms/Android/*.android.st` / interop when shipping production Android (set MAUI `UseFakeForTesting` false).

## Platforms sketch (optional later)

```smalltalk
"Platforms/Android/AgeSignals.android.st — only when wiring live Play Age Signals"
Object subclass: #AgeSignalsNative
    instanceVariableNames: ''
    classVariableNames: ''.

AgeSignalsNative class >> checkAgeSignals [
    <protocol: 'native-android'>
    "TODO: AgeSignalsManagerFactory.Create(context).CheckAgeSignals(…) → dispatch #callSignals with payload"
    ^ nil
]
```
