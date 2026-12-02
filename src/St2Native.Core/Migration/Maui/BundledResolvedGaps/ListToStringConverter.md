# Migration gap — ListToStringConverter

- **Category:** `Other`
- **Source:** `ListToStringConverterPage` Label with `ListToStringConverter` Separator=" "
- **Message:** Label mirrored raw list instead of joined string.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#itemSource -> #( 'This' 'Is' 'The' 'ListToStringConverter' ).

add: (Label new text: ((model at: #itemSource) listToStringSeparator: ' '); yourself).
```

## Host / emitter notes

- Interpreter: `listToStringSeparator:` (skips blank items, like MAUI).
- Emitter maps `ListToStringConverter` Text bindings; default separator space (sample resource Separator).
