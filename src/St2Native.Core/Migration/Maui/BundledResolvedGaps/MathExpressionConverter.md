# Migration gap — MathExpressionConverter

- **Category:** `Other`
- **Source:** `MathExpressionConverterPage` Stepper + FormattedText Spans with `x/2` and `x*5`
- **Message:** Stepper was a ± Button stub; math labels had no results.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#sliderValue -> 50.

#setSliderValue -> [
    model at: #sliderValue putImmutable: (msg at: #value) asNumber
].

add: (Label new text: ('Divided by 2 equals: ' , ((((model at: #sliderValue) asNumber) mathExpression: 'x/2') asString)); yourself).
add: (Label new text: ('Multiplied by 5 equals: ' , ((((model at: #sliderValue) asNumber) mathExpression: 'x*5') asString)); yourself).
```

## Host / emitter notes

- Interpreter: `mathExpression:` with `x` and `+ - * / ( )`.
- Parser: FormattedText MathExpression Spans hoist into Text binding + prefix.
- Emitter maps `MathExpressionConverter` Text bindings.
