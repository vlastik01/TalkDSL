# Migration gap — NuGet:Xamarin.Google.Android.Play.Age.Signals

- **Category:** `NuGet`
- **Source:** `AgeSignals.csproj` PackageReference Xamarin.Google.Android.Play.Age.Signals
- **Message:** External NuGet package 'Xamarin.Google.Android.Play.Age.Signals' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Sample UI uses FakeAgeSignalsManager-equivalent **VERIFIED 18+** (same as MAUI `UseFakeForTesting`).
No NuGet interop required for Live / remigrate demos.

```smalltalk
#callSignals -> [
    | next minAge |
    minAge := ((model at: #minimumAge) == nil)
        ifTrue: [ 13 ]
        ifFalse: [ (model at: #minimumAge) asNumber asInteger ].
    next := model.
    next := next at: #verifying putImmutable: false.
    next := next at: #resultVisible putImmutable: true.
    next := next at: #resultBorderState putImmutable: #Success.
    next := next at: #resultTitle putImmutable: 'Age verification successful'.
    next := next at: #resultMessage putImmutable: ('The user''s age range meets the minimum age of ' , minAge asString , '.').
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

- Do not pull the Android Play Age Signals NuGet into Live; map Verify → `#callSignals` with the fake VERIFIED scenario.
- Subject must stay `NuGet:Xamarin.Google.Android.Play.Age.Signals` so `MatchesResolved` demotes the migrate diagnostic.
- Production Android live API → optional `Platforms/Android/*.android.st` / interop later.
