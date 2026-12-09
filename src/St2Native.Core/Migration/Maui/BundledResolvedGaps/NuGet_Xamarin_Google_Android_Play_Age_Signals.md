# Migration gap — NuGet:Xamarin.Google.Android.Play.Age.Signals

- **Category:** `NuGet`
- **Source:** `AgeSignals.csproj` PackageReference Xamarin.Google.Android.Play.Age.Signals
- **Message:** External NuGet package 'Xamarin.Google.Android.Play.Age.Signals' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Live / desktop: `AgeSignalsNative checkAgeSignals` returns a FakeAgeSignalsManager-equivalent **VERIFIED 18+** dict.

Android device: `Platforms/Android/AgeSignalsNative.android.st` → `AgeSignalsPlayBridge.checkAgeSignals()` (real Play Age Signals AAR).

```smalltalk
#checkAgeClicked -> [
    next withCmd: (Cmd
        key: #ageSignals
        run: [ AgeSignalsNative checkAgeSignals ]
        onSuccess: [ :payload | #{ #type -> #ageSignalsResult. #payload -> payload } ]
        onError: [ :err | #{ #type -> #ageSignalsResult. #payload -> #{ #ok -> false. #error -> err asString } } ])
].
#ageSignalsResult -> [
    self applySignals: (msg at: #payload) model: model
].
```

## Host / emitter notes

- Subject must stay `NuGet:Xamarin.Google.Android.Play.Age.Signals` so `MatchesResolved` demotes the migrate diagnostic.
- KotlinAndroid copies `Platforms/Android/libs/*.aar` + `*.kt` bridges; MainActivity sets `TalkDSLAndroid.hostContext`.
- Google may still return Play error **-1** while the live API is paused — UI maps that to Unavailable (same as MAUI with `UseFakeForTesting = false`).
