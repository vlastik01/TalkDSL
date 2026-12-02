# Migration gap — MultiMathExpressionConverter

- **Category:** `Other`
- **Source:** `MultiMathExpressionConverterPage` MultiBinding sum + DataTrigger `>= 60`
- **Message:** Sum Label empty; validation Label always green; hollow DataTrigger stub.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
| sum ok |
sum := ('x0 + x1 + x2' multiMathValues: ((((#( ) addImmutable: ((model at: #x0) asNumber)) addImmutable: ((model at: #x1) asNumber)) addImmutable: ((model at: #x2) asNumber))).
ok := ('x0 + x1 + x2 >= 60' multiMathValues: ((((#( ) addImmutable: ((model at: #x0) asNumber)) addImmutable: ((model at: #x1) asNumber)) addImmutable: ((model at: #x2) asNumber))).

add: (Label new text: sum asString; yourself).
add: (Label new
    text: (ok ifTrue: [ 'Valid: Value greater than or equal to 60' ] ifFalse: [ 'Error: Value not greater than or equal to 60' ]);
    color: (ok ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]);
    yourself).
```

## Host / emitter notes

- Interpreter: `multiMathValues:` on formula strings (`x0`… + comparisons).
- Parser: MultiBinding under Label.Text / DataTrigger.Binding stamps MultiMath keys.
- Emitter: result Label + validation ifTrue:ifFalse: from Triggered setters.
