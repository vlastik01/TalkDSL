"Reusable NavigationPage stack chrome: Flyout-matched 320ms slide on scroll body (#navPage)."

SmalltalkObject subclass: #NavStackChrome
    instanceVariableNames: ''
    classVariableNames: ''.

NavStackChrome class >> navTransitionKey [
    <protocol: 'navigation-stack'>
    ^ #navTransition
]

NavStackChrome class >> navAnimationKey [
    <protocol: 'navigation-stack'>
    ^ #navPage
]

NavStackChrome class >> initFields [
    <protocol: 'navigation-stack'>
    ^ #{ #navTransition -> #none }
]

NavStackChrome class >> withNav: kind model: next [
    <protocol: 'navigation-stack'>
    | animated key animKey |
    key := self navTransitionKey.
    animKey := self navAnimationKey.
    animated := next at: key putImmutable: kind.
    ^ animated withCmd: (Cmd animate: animKey)
]

NavStackChrome class >> navAnimFor: model [
    <protocol: 'navigation-stack'>
    | t |
    t := (model at: (self navTransitionKey)) asString.
    (t = 'push') ifTrue: [ ^ Anim slideInFromRight ].
    (t = 'pop') ifTrue: [ ^ Anim slideInFromLeft ].
    ^ nil
]

NavStackChrome class >> applyToScroll: scroll model: model [
    <protocol: 'navigation-stack'>
    ^ scroll
        animationKey: (self navAnimationKey);
        animate: (self navAnimFor: model);
        yourself
]
