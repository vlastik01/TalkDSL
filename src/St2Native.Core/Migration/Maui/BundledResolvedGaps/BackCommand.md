# Migration gap — BackCommand

- **Category:** `Other`
- **Source:** `Shell.Current.GoToAsync("..")` back commands (Xaminals MonkeyDetailViewModel)
- **Status:** Resolved
- **Message:** Shell pop is an MVU `#back` that clears the detail selection and pops `#stack`.

## Implemented Smalltalk

```smalltalk
#back -> [
    | stack next |
    stack := model at: #stack.
    stack := (stack == nil) ifTrue: [ #( ) ] ifFalse: [ stack ].
    next := model at: #selected putImmutable: nil.
    next at: #stack putImmutable: ((stack size) = 0 ifTrue: [ #( ) ] ifFalse: [ stack removeAtImmutable: (stack size) ])
].
```

## Host / emitter notes

- The Shell chrome hub also pops with `NavStackChrome withNav: #pop`.
- Monkey Details uses the custom `back.png` button; other detail pages use the bar back control. Both dispatch `#back`.
