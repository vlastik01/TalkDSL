# Migration gap — NuGet:Xamarin.Google.Android.Play.Age.Signals

- **Category:** `NuGet`
- **Source:** `AgeSignals.csproj`
- **Message:** External NuGet package 'Xamarin.Google.Android.Play.Age.Signals' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog + Android Play bridge).

## Implemented Smalltalk

- **Live / desktop:** Shared `AgeSignalsNative checkAgeSignals` → fake VERIFIED 18+.
- **Android:** `Platforms/Android/AgeSignalsNative.android.st` → `AgeSignalsPlayBridge` + `age-signals.aar` (real Play API).
- **iOS:** `Platforms/iOS/AgeSignalsNative.ios.st` → `AgeSignalsAppleBridge` (Declared Age Range).
- **Windows:** `Platforms/Windows/AgeSignalsNative.win.st` → `AgeSignalsWindowsBridge` (User age consent).

```smalltalk
#checkAgeClicked -> [
    next withCmd: (Cmd
        key: #ageSignals
        run: [ AgeSignalsNative checkAgeSignals ]
        onSuccess: [ :payload | #{ #type -> #ageSignalsResult. #payload -> payload } ]
        onError: [ :err | …Unavailable payload… ])
].
```

## Host / emitter notes

- AAR: `Platforms/Android/libs/age-signals.aar` (from Xamarin.Google.Android.Play.Age.Signals NuGet).
- Bridges: `AgeSignalsPlayBridge.kt`, `Platforms/iOS/AgeSignalsAppleBridge.swift`, `Platforms/Windows/AgeSignalsWindowsBridge.cs`, and `talkdsl.interop.json`.
- If Play returns error **-1**, result card shows **Unavailable** (API paused / outdated Play Store) — not the fake success path.
