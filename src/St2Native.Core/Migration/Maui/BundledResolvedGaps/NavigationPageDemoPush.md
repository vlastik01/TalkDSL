# Migration gap — NavigationPage StyleId push

- **Category:** `Pages`
- **Source:** MAUI `NavigationPageDemoPage` buttons (`StyleId="LabelDemoPage"` + `Clicked="OnButtonClicked"` → `PushAsync`)
- **Message:** Migrated buttons dispatched hollow `#buttonClicked`; TalkDSL gallery push is `#openControl` + route.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `NavigationPageDemoPush_*` share subject.

## Implemented Smalltalk

```smalltalk
"In view:dispatch: — StyleId LabelDemoPage → #labelDemo (same for Image/BoxView/WebView)"
add: (Button new
    text: 'Go to Label demo page';
    onTap: [ dispatch value: #{ #type -> #openControl. #route -> #labelDemo } ];
    yourself).
add: (Button new
    text: 'Go to Image demo page';
    onTap: [ dispatch value: #{ #type -> #openControl. #route -> #imageDemo } ];
    yourself).
add: (Button new
    text: 'Go to BoxView demo page';
    onTap: [ dispatch value: #{ #type -> #openControl. #route -> #boxViewDemo } ];
    yourself).
add: (Button new
    text: 'Go to WebView demo page';
    onTap: [ dispatch value: #{ #type -> #openControl. #route -> #webViewDemo } ];
    yourself).
```

Host gallery (`ControlGalleryApp`) already handles `#openControl` → stack push + pageApp.

## Host / emitter notes

- `TalkDSLMvuEmitter`: Button with `StyleId` ending in `DemoPage` / `Demo` + `Clicked` → `#openControl` route (`TryMapStyleIdDemoPushRoute`).
- Do not map NavigationPageDemo `OnButtonClicked` to the ButtonClickCounter `#buttonClicked` pattern (that needs `clickTotal` / `"button click"` label).
