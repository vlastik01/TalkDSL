# Migration gap — ShowConfirmBooking

- **Category:** `Navigation`
- **Source:** `DialogService.ShowConfirmAsync` then `HasBooking` + `NavigateToAsync<MainViewModel>`
- **Message:** BOOK NOW left a hollow `#booking` stub because confirm is async.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
#booking -> [
    | next |
    next := model.
    next := next at: #popupKind putImmutable: #alertYesNo.
    next := next at: #popupTitle putImmutable: 'Booking'.
    next := next at: #popupMessage putImmutable: ('Do you want to book a room in ' , ((model at: #hotelName) asString) , '?').
    next := next at: #popupAccept putImmutable: 'Yes'.
    next := next at: #popupCancel putImmutable: 'No'.
    next
].

#popupAccept -> [
    | next |
    next := model at: #popupKind putImmutable: #none.
    next := next at: #hasBooking putImmutable: true.
    next at: #stack putImmutable: (#( ) addImmutable: #mainView)
].

#popupCancel -> [
    model at: #popupKind putImmutable: #none
].
```

## Host / emitter notes

- `ShowConfirmAsync` opens `ModalLayer` Yes/No chrome (`#popupKind` `#alertYesNo`).
- Yes sets `#hasBooking` and replaces the stack with `#mainView`.
- No clears `#popupKind` and stays on the hotel page.
