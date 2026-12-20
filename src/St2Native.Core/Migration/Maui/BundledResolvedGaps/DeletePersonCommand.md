# Migration gap — DeletePersonCommand

- **Category:** `Other`
- **Source:** `People.Remove(People.FirstOrDefault(p => p.Name.Equals(name)))`
- **Status:** Resolved
- **Message:** Remove the list item whose field equals the command parameter.

## Implemented Smalltalk

```smalltalk
#deletePerson -> [
    model at: #people putImmutable: ((model at: #people) select: [ :item | ((((item at: #name) asString) = ((msg at: #value) asString)) not) ])
]
```

## Host / emitter notes

The analyzer lowers `Remove(FirstOrDefault(p => p.Field.Equals(name)))` to a `select:` that keeps every other row. The Delete button passes `CommandParameter` as `msg` `#value`.
