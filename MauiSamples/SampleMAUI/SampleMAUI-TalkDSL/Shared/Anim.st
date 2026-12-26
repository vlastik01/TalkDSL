"Deterministic chrome animation specs. Copy this class into any TalkDSL project.
Host plays #kind; these methods only return immutable dicts (same args → same spec)."

SmalltalkObject subclass: #Anim
    instanceVariableNames: ''
    classVariableNames: ''.

Anim class >> scalePulse [
    <protocol: 'animation'>
    ^ #{
        #kind -> #scalePulse.
        #to -> 1.2.
        #ms -> 100
    }
]

Anim class >> scalePulseTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{
        #kind -> #scalePulse.
        #to -> to.
        #ms -> ms
    }
]

Anim class >> scaleFadePulseTo: to opacity: opacity ms: ms [
    <protocol: 'animation'>
    "MAUI TouchBehavior PressedScale + PressedOpacity — host holds while pressed."
    ^ #{
        #kind -> #scalePulse.
        #to -> to.
        #opacity -> opacity.
        #ms -> ms
    }
]

Anim class >> scaleTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{
        #kind -> #scaleTo.
        #to -> to.
        #ms -> ms
    }
]

Anim class >> scaleTo: to from: from ms: ms [
    <protocol: 'animation'>
    "MAUI ScaleTo after state swap — snap to from, then tween to to."
    ^ #{
        #kind -> #scaleTo.
        #from -> from.
        #to -> to.
        #ms -> ms
    }
]

Anim class >> fadePulse [
    <protocol: 'animation'>
    ^ #{
        #kind -> #fadePulse.
        #to -> 0.2.
        #ms -> 300
    }
]

Anim class >> fadePulseTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{
        #kind -> #fadePulse.
        #to -> to.
        #ms -> ms
    }
]

Anim class >> fadeTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{
        #kind -> #fadeTo.
        #to -> to.
        #ms -> ms
    }
]

Anim class >> fadeTo: to from: from ms: ms [
    <protocol: 'animation'>
    "MAUI FadeTo after state swap — snap to from, then tween to to."
    ^ #{
        #kind -> #fadeTo.
        #from -> from.
        #to -> to.
        #ms -> ms
    }
]

Anim class >> slideUp [
    <protocol: 'animation'>
    ^ #{
        #kind -> #slideUp.
        #to -> 120.
        #ms -> 220
    }
]

Anim class >> slideUpTo: to ms: ms easing: easing [
    <protocol: 'animation'>
    "MAUI EasingCard / TranslateTo with Easing — host ApplyEasing on #slideUp."
    ^ #{
        #kind -> #slideUp.
        #to -> to.
        #ms -> ms.
        #easing -> easing
    }
]

Anim class >> slideDown [
    <protocol: 'animation'>
    ^ #{
        #kind -> #slideDown.
        #to -> 120.
        #ms -> 220
    }
]

Anim class >> slideDownTo: to ms: ms easing: easing [
    <protocol: 'animation'>
    ^ #{
        #kind -> #slideDown.
        #to -> to.
        #ms -> ms.
        #easing -> easing
    }
]

Anim class >> backgroundColorTo: bg textColor: fg ms: ms easing: easing rate: rate [
    <protocol: 'animation'>
    "MAUI BackgroundColorTo + contrast text (ColorToColorForTextConverter)."
    ^ #{
        #kind -> #colorTo.
        #background -> bg.
        #foreground -> fg.
        #ms -> ms.
        #easing -> easing.
        #rate -> rate
    }
]

Anim class >> textColorTo: fg ms: ms easing: easing rate: rate [
    <protocol: 'animation'>
    "MAUI TextColorTo on ITextStyle (Label)."
    ^ #{
        #kind -> #colorTo.
        #foreground -> fg.
        #ms -> ms.
        #easing -> easing.
        #rate -> rate
    }
]

Anim class >> rotateTo: to ms: ms easing: easing [
    <protocol: 'animation'>
    "MAUI RotateToAsync — degrees, host ApplyEasing."
    ^ #{
        #kind -> #rotateTo.
        #to -> to.
        #ms -> ms.
        #easing -> easing
    }
]

Anim class >> translateToX: x y: y ms: ms easing: easing [
    <protocol: 'animation'>
    "MAUI TranslateToAsync."
    ^ #{
        #kind -> #translateTo.
        #x -> x.
        #y -> y.
        #ms -> ms.
        #easing -> easing
    }
]

Anim class >> parallel: anims [
    <protocol: 'animation'>
    ^ #{
        #kind -> #parallel.
        #anims -> anims
    }
]

Anim class >> sequence: anims [
    <protocol: 'animation'>
    ^ #{
        #kind -> #sequence.
        #anims -> anims
    }
]

Anim class >> slideInFromRight [
    <protocol: 'animation'>
    "NavigationPage push — 320ms CubicEaseOut (Flyout host chrome)."
    ^ #{
        #kind -> #slideInFromRight.
        #ms -> 320.
        #easing -> #CubicOut
    }
]

Anim class >> slideInFromLeft [
    <protocol: 'animation'>
    "NavigationPage pop — leading-edge enter."
    ^ #{
        #kind -> #slideInFromLeft.
        #ms -> 320.
        #easing -> #CubicOut
    }
]

Anim class >> modalSlideUp [
    <protocol: 'animation'>
    "PushModalAsync — opaque full-height slide up (#to 0 → host Bounds.Height; no fade)."
    ^ #{
        #kind -> #slideUp.
        #to -> 0.
        #ms -> 320.
        #easing -> #CubicOut
    }
]

Anim class >> modalSlideDown [
    <protocol: 'animation'>
    "PopModalAsync — opaque full-height slide down (list stays under via stackBase:)."
    ^ #{
        #kind -> #slideDown.
        #to -> 0.
        #ms -> 320.
        #easing -> #CubicOut
    }
]

Anim class >> vibrate [
    <protocol: 'animation'>
    ^ self vibrateMs: 2000
]

Anim class >> vibrateMs: ms [
    <protocol: 'animation'>
    "Host plays a decaying shake for ms, then the rest of onTap: runs."
    ^ #{
        #kind -> #vibrate.
        #ms -> ms
    }
]
