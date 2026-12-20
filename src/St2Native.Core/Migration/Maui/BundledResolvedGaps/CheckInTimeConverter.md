# Migration gap — CheckInTimeConverter

- **Category:** `Other`
- **Source:** Booking hotel Information labels `CheckInTime` / `CheckOutTime`
- **Message:** Labels showed raw `12:00:00` instead of `HH:mm tt`.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
Label new
    text: ((model at: #checkInTime) asString asCheckInTime);
    yourself.
```

## Host / emitter notes

- `asCheckInTime` matches MAUI `CheckInTimeConverter`: `DateTime.Parse` then `ToString("HH:mm tt")`.
- Parse failure returns the original string.
