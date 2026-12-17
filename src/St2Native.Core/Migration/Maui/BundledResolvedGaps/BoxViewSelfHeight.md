# Migration gap — BoxView Self height

- **Category:** `Other`
- **Source:** `HeightRequest="{Binding Source={RelativeSource Self}, Path=WidthRequest}"`
- **Status:** Resolved
- **Message:** A BoxView whose height binds to its own width is a square.

## Implemented Smalltalk

```smalltalk
Card new
    width: 200;
    height: 200;
    backgroundColor: '#F43F5E';
    yourself
```

## Host / emitter notes

- When `HeightRequest` is a RelativeSource Self binding to `WidthRequest`, the hoister copies the numeric `WidthRequest`.
