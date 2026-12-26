# TalkDSL — reusable `Anim` specs

- **Category:** `Animation`
- **Status:** Resolved (bundled TalkDSL catalog). Copy `Anim.st` into any project's `Shared/`.

## Implemented Smalltalk

```smalltalk
SmalltalkObject subclass: #Anim
    instanceVariableNames: ''
    classVariableNames: ''.

Anim class >> scalePulse [
    ^ #{ #kind -> #scalePulse. #to -> 1.2. #ms -> 100 }
]

Anim class >> scaleTo: to ms: ms [
    ^ #{ #kind -> #scaleTo. #to -> to. #ms -> ms }
]

Anim class >> scaleTo: to from: from ms: ms [
    ^ #{ #kind -> #scaleTo. #from -> from. #to -> to. #ms -> ms }
]

Anim class >> fadePulse [
    ^ #{ #kind -> #fadePulse. #to -> 0.2. #ms -> 300 }
]

Anim class >> fadeTo: to ms: ms [
    ^ #{ #kind -> #fadeTo. #to -> to. #ms -> ms }
]

Anim class >> fadeTo: to from: from ms: ms [
    ^ #{ #kind -> #fadeTo. #from -> from. #to -> to. #ms -> ms }
]

Anim class >> slideUp [
    ^ #{ #kind -> #slideUp. #to -> 120. #ms -> 220 }
]

Anim class >> slideUpTo: to ms: ms easing: easing [
    "MAUI EasingCard / TranslateTo with Easing — host ApplyEasing on #slideUp."
    ^ #{ #kind -> #slideUp. #to -> to. #ms -> ms. #easing -> easing }
]

Anim class >> slideDown [
    ^ #{ #kind -> #slideDown. #to -> 120. #ms -> 220 }
]

Anim class >> slideDownTo: to ms: ms easing: easing [
    ^ #{ #kind -> #slideDown. #to -> to. #ms -> ms. #easing -> easing }
]

Anim class >> backgroundColorTo: bg textColor: fg ms: ms easing: easing rate: rate [
    ^ #{ #kind -> #colorTo. #background -> bg. #foreground -> fg. #ms -> ms. #easing -> easing. #rate -> rate }
]

Anim class >> textColorTo: fg ms: ms easing: easing rate: rate [
    ^ #{ #kind -> #colorTo. #foreground -> fg. #ms -> ms. #easing -> easing. #rate -> rate }
]

Anim class >> rotateTo: to ms: ms easing: easing [
    ^ #{ #kind -> #rotateTo. #to -> to. #ms -> ms. #easing -> easing }
]

Anim class >> translateToX: x y: y ms: ms easing: easing [
    ^ #{ #kind -> #translateTo. #x -> x. #y -> y. #ms -> ms. #easing -> easing }
]

Anim class >> parallel: anims [
    ^ #{ #kind -> #parallel. #anims -> anims }
]

Anim class >> sequence: anims [
    ^ #{ #kind -> #sequence. #anims -> anims }
]

Anim class >> slideInFromRight [
    "NavigationPage push — 320ms CubicEaseOut (Flyout host chrome)."
    ^ #{ #kind -> #slideInFromRight. #ms -> 320. #easing -> #CubicOut }
]

Anim class >> slideInFromLeft [
    "NavigationPage pop — leading-edge enter."
    ^ #{ #kind -> #slideInFromLeft. #ms -> 320. #easing -> #CubicOut }
]

Anim class >> modalSlideUp [
    "PushModalAsync — opaque full-height slide up (#to 0 → host Bounds.Height; no fade)."
    ^ #{ #kind -> #slideUp. #to -> 0. #ms -> 320. #easing -> #CubicOut }
]

Anim class >> modalSlideDown [
    "PopModalAsync — opaque full-height slide down (list stays under via stackBase:)."
    ^ #{ #kind -> #slideDown. #to -> 0. #ms -> 320. #easing -> #CubicOut }
]

Anim class >> vibrate [
    ^ self vibrateMs: 2000
]

Anim class >> vibrateMs: ms [
    ^ #{ #kind -> #vibrate. #ms -> ms }
]
```

Host kinds also used by BotAnim demos (`RotateToAsync` / `ScaleToAsync` / `TranslateToAsync`): `#rotateTo`, `#translateTo`, `#parallel`, `#sequence` (Live `PlayWidgetAnimationCoreAsync`).

Use on widgets:

```smalltalk
Label new
    text: 'Click this Label';
    onTap: [ dispatch value: #animation ];
    animateOnTap: Anim scalePulse;
    yourself
```

Color tween (MAUI `BackgroundColorTo` / `TextColorTo`):

```smalltalk
Card new
    animationKey: #colorBorder;
    animate: (Anim backgroundColorTo: '#FFC0CB' textColor: '#000000' ms: 1500 easing: 'Linear' rate: 16);
    yourself.

"then" next withCmd: (Cmd animate: #colorBorder)
```

Same args → same dict. Host still plays `#kind`; new effects need a host change.

**Android (Kotlin Compose):** `Cmd animate:` → `TalkDSLAnimateHook` → `TalkDSLAnimationBus` → widgets with `animationKey:` / `animate:` (`scaleTo`, `rotateTo`, `parallel`, `sequence`, pulses, fades; SpringOut / CubicOut / Linear). Remigrate fills this via `KotlinEmitter` + `KotlinAndroidEmitter` (no Shared `.st` hand-tune). `TalkDSLAnimChrome` rests at ≥1 after a completed enter so a lost `Cmd animate:` still leaves chrome readable; pending enter-from-zero stays at `from` until play. Overlay-centered chrome uses MAUI fit scale (`0.9 * boardWidth / contentWidth`, or full width for play-again) as the ScaleTo target; Android `Overlay` wraps to the base layer (not `fillMaxWidth`) so fit uses garden/board width. Enter `LaunchedEffect` must not key on fit `targetScale` (that cancelled mid-`snapTo(0)` and left Play again invisible). Late fit adjusts only after enter finishes — never snap mid Linear/SpringOut (that jumped TOO BAD from speck → full board). Cancellation restores a visible scale. End-game retention clears only when `boardGeneration` bumps.
