# Migration gap — CompareConverter

- **Category:** `Other`
- **Source:** `CompareConverterPage` Slider + `CompareConverter` / `CompareDoubleToColorConverter`
- **Message:** Binding converters not lowered into Smalltalk; Slider previously stubbed as ± buttons.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setSliderValue -> [
    model at: #sliderValue putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Slider new
    value: (model at: #sliderValue);
    min: 0;
    max: 10;
    onChange: [ :val | dispatch value: #{ #type -> #setSliderValue. #value -> val } ];
    yourself).
add: (Label new
    text: 'The background of this label will be green if the value of the slider is greater than 50%, and red otherwise.';
    padding: 4;
    color: '#000000';
    backgroundColor: (((model at: #sliderValue) asNumber) compareConverter: #Greater comparingValue: 5 trueObject: '#90EE90' falseObject: '#DB7093');
    yourself).
add: (Label new
    text: (((model at: #sliderValue) asNumber) compareConverter: #GreaterOrEqual comparingValue: 5) asString;
    yourself).
```

## Host / emitter notes

- Live hosts first-class `Slider` (min:/max:/value:/onChange:).
- Interpreter: `asNumber`, `compareConverter:comparingValue:` (bool), `compareConverter:comparingValue:trueObject:falseObject:`.
- Threshold `5` is mid-range of Slider `0..10` (“50%” in the sample copy).
