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

Anim class >> fadePulse [
    ^ #{ #kind -> #fadePulse. #to -> 0.2. #ms -> 300 }
]
```

Use on widgets:

```smalltalk
Label new
    text: 'Click this Label';
    onTap: [ dispatch value: #animation ];
    animateOnTap: Anim scalePulse;
    yourself
```

Same `to` / `ms` → same dict. Host still plays `#kind`; new effects need a host change.
