# Migration gap — AppResources x:Static and localized flags

- **Category:** `Other`
- **Source:** `{x:Static strings:AppResources.Key}`, `*.resx`, platform `flag.png`, and `CultureInfo.CurrentUICulture.NativeName`
- **Message:** Live showed the raw `{x:Static strings:AppResources…}` markup. The Notes page had no culture name and no flag.
- **Status:** Resolved (migrator reads resx and MaterialIcons constants, copies the current-culture platform image, and Live reads the culture name).

## Implemented Smalltalk

```smalltalk
add: (Label new text: ('' currentUiCultureNativeName) asUppercase; yourself).
add: (Label new text: 'Notes'; yourself).
add: (Image new source: 'flag.png'; width: 100; yourself).
add: (TextField new text: (model at: #noteText) asString; placeholder: 'e.g. Get Milk'; focusKey: #noteText; onChange: [ :val | dispatch value: #{ #type -> #setNoteText. #value -> val } ]; yourself).
add: (Button new text: 'Add Note'; onTap: [ dispatch value: #addNote ]; yourself).
add: (Button new text: 'Settings'; onTap: [ dispatch value: #{ #type -> #pushPage. #value -> #settings } ]; yourself).
flowDirection: (((model at: #rtlFlow) == true) ifTrue: [ #rtl ] ifFalse: [ #ltr ])
```

## Host / emitter notes

- Resolve `{x:Static …AppResources.Key}` from `AppResources.resx` and the current UI culture, falling back to the neutral resx.
- Resolve `{x:Static local:MaterialIcons.Name}` from the C# constants.
- Copy the current-culture platform image (`en.lproj/flag.png` on Mac) to `Assets/flag.png`.
- A Label assigned `CultureInfo.CurrentUICulture.NativeName` emits `currentUiCultureNativeName`.
- A Clicked handler that `PushAsync`s a page emits `#pushPage`.
- A Switch that sets `FlowDirection.RightToLeft` emits `flowDirection:` and Live, Swift, and Kotlin mirror the page.
- An unbound Entry beside `AppResources.AddButton` emits `#noteText`, `#setNoteText`, and `#addNote`. Add Note appends the trimmed field text to `#notes` and clears the field. Live and the desktop host copy the mounted field into the model on tap (`EntryTextOnTap`).
