"Reusable PushModalAsync / PopModalAsync chrome: slide up on open, slide down on dismiss."

SmalltalkObject subclass: #ModalPageChrome
    instanceVariableNames: ''
    classVariableNames: ''.

ModalPageChrome class >> modalTransitionKey [
    <protocol: 'modal-navigation'>
    ^ #modalTransition
]

ModalPageChrome class >> modalAnimationKey [
    <protocol: 'modal-navigation'>
    ^ #modalPage
]

ModalPageChrome class >> modalDurationMs [
    <protocol: 'modal-navigation'>
    "Match Anim modalSlide* and Cmd delay before #modalPopFinished."
    ^ 320
]

ModalPageChrome class >> initFields [
    <protocol: 'modal-navigation'>
    ^ #{ #modalTransition -> #none }
]

ModalPageChrome class >> withModal: kind model: next [
    <protocol: 'modal-navigation'>
    | animated key animKey |
    key := self modalTransitionKey.
    animKey := self modalAnimationKey.
    animated := next at: key putImmutable: kind.
    ^ animated withCmd: (Cmd animate: animKey)
]

ModalPageChrome class >> withModalPop: next [
    <protocol: 'modal-navigation'>
    "Keep #page on the modal, play slideDown, then #modalPopFinished swaps back to the list."
    | primed |
    primed := next at: (self modalTransitionKey) putImmutable: #pop.
    ^ primed withCmd: (Cmd batch: #(
        (Cmd animate: #modalPage)
        (Cmd delay: 320 key: #modalPop msg: #modalPopFinished)
    ))
]

ModalPageChrome class >> modalAnimFor: model [
    <protocol: 'modal-navigation'>
    | t |
    t := (model at: (self modalTransitionKey)) asString.
    (t = 'push') ifTrue: [ ^ Anim modalSlideUp ].
    (t = 'pop') ifTrue: [ ^ Anim modalSlideDown ].
    ^ nil
]

ModalPageChrome class >> applyToPage: page model: model [
    <protocol: 'modal-navigation'>
    ^ page
        animationKey: (self modalAnimationKey);
        animate: (self modalAnimFor: model);
        yourself
]

ModalPageChrome class >> stackBase: basePage modal: modalPage model: model [
    <protocol: 'modal-navigation'>
    "MAUI PushModalAsync keeps the underlying page; slide the modal over it (opaque, no scrim)."
    ^ Overlay new
        add: basePage;
        add: (self applyToPage: modalPage model: model);
        yourself
]
