# Migration gap — DeleteEmployeeCommand

- **Category:** `Other`
- **Source:** `Employees.Remove(employee as Person)`
- **Status:** Resolved
- **Message:** Delete removes the tapped employee from the list.

## Implemented Smalltalk

```smalltalk
#deleteEmployee -> [
    model at: #employees putImmutable: ((model at: #employees) select: [ :row | (row = (msg at: #value)) not ])
]
```

## Host / emitter notes

- `CommandParameter="{Binding}"` passes the row dictionary as `item`.
- Seeded people keep `#forename`, `#surname`, and computed `#fullname`.
