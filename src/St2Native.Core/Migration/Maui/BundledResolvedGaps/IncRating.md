# Migration gap — IncRating

- **Category:** `Other`
- **Source:** `RatingViewXamlPage` rating steppers
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#incRating -> [
    | next r m |
    m := (model at: #maximumRatings) asNumber asInteger.
    r := ((model at: #rating) asNumber asInteger) + 1.
    (r > m) ifTrue: [ r := m ].
    next := model at: #rating putImmutable: r.
    next at: #status putImmutable: ('Rating ' , r asString , ' / ' , m asString)
].

#decRating -> [
    | next r m |
    m := (model at: #maximumRatings) asNumber asInteger.
    r := ((model at: #rating) asNumber asInteger) - 1.
    (r < 0) ifTrue: [ r := 0 ].
    next := model at: #rating putImmutable: r.
    next at: #status putImmutable: ('Rating ' , r asString , ' / ' , m asString)
].

#incMax -> [
    | next m |
    m := ((model at: #maximumRatings) asNumber asInteger) + 1.
    (m > 10) ifTrue: [ m := 10 ].
    next := model at: #maximumRatings putImmutable: m.
    next at: #status putImmutable: ('Max ' , m asString)
].

#decMax -> [
    | next m r |
    m := ((model at: #maximumRatings) asNumber asInteger) - 1.
    (m < 1) ifTrue: [ m := 1 ].
    r := (model at: #rating) asNumber asInteger.
    (r > m) ifTrue: [ r := m ].
    next := model at: #maximumRatings putImmutable: m.
    next := next at: #rating putImmutable: r.
    next at: #status putImmutable: ('Max ' , m asString)
].
```
