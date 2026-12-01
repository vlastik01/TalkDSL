"Deterministic chrome animation specs. Copy this class into any TalkDSL project.
Host plays #kind; these methods only return immutable dicts (same args → same spec)."
SmalltalkObject subclass: #Anim
    instanceVariableNames: ''
    classVariableNames: ''.

Anim class >> scalePulse [
    <protocol: 'animation'>
    ^ #{ #kind -> #scalePulse. #to -> 1.2. #ms -> 100 }
]

Anim class >> scalePulseTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{ #kind -> #scalePulse. #to -> to. #ms -> ms }
]

Anim class >> scaleFadePulseTo: to opacity: opacity ms: ms [
    <protocol: 'animation'>
    "MAUI TouchBehavior PressedScale + PressedOpacity — host holds while pressed."
    ^ #{ #kind -> #scalePulse. #to -> to. #opacity -> opacity. #ms -> ms }
]

Anim class >> scaleTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{ #kind -> #scaleTo. #to -> to. #ms -> ms }
]

Anim class >> fadePulse [
    <protocol: 'animation'>
    ^ #{ #kind -> #fadePulse. #to -> 0.2. #ms -> 300 }
]

Anim class >> fadePulseTo: to ms: ms [
    <protocol: 'animation'>
    ^ #{ #kind -> #fadePulse. #to -> to. #ms -> ms }
]

Anim class >> slideUp [
    <protocol: 'animation'>
    ^ #{ #kind -> #slideUp. #to -> 120. #ms -> 220 }
]

Anim class >> slideDown [
    <protocol: 'animation'>
    ^ #{ #kind -> #slideDown. #to -> 120. #ms -> 220 }
]
