# Migration gap — ImageButtonClickCounter

- **Category:** `Input`
- **Source:** MAUI `<ImageButton Clicked="OnImageButtonClicked" />` + code-behind click total / `"N ImageButton click(s)"` label
- **Message:** Migrated ImageButton had no `onTap:` and a static click label; height-only images collapsed to a 56px-wide thumbnail.
- **Status:** Resolved (bundled TalkDSL catalog + Live/desktop/Android host).

## Implemented Smalltalk

```smalltalk
ImageButtonDemoPageApp >> init [
    ^ #{
        #imageButtonClickCount -> 0.
        #imageButtonClickStatus -> '0 ImageButton clicks'
    }
]

ImageButtonDemoPageApp >> update: msg model: model [
    ^ msg match: #{
        #imageButtonClicked -> [
            | next count status |
            count := model at: #imageButtonClickCount.
            (count == nil) ifTrue: [ count := 0 ].
            count := (count asInteger) + 1.
            status := (count asString) , ' ImageButton click' , (count = 1 ifTrue: [ '' ] ifFalse: [ 's' ]).
            next := model at: #imageButtonClickCount putImmutable: count.
            next at: #imageButtonClickStatus putImmutable: status
        ].
        #_ -> [ model ]
    }
]

^ ImageButton new
    source: 'dotnet_bot.png';
    height: 160;
    alignment: #center;
    onTap: [ dispatch value: #imageButtonClicked ];
    yourself
```

## Host / emitter notes

`MauiProjectScanner` sets `HasImageButtonClickCounter` for `OnImageButtonClicked` / `"ImageButton click"`. `TalkDSLMvuEmitter` seeds `#imageButtonClickCount` / `#imageButtonClickStatus` (separate from Button `#clickCount`), emits `#imageButtonClicked`, and rebinds the status Label. Live/desktop/Android leave width unset when only `height:` is declared so Uniform/Fit keeps aspect (MAUI HeightRequest-only ImageButton).
