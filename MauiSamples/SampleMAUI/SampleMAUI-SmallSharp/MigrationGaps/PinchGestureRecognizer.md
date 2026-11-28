# Migration gap — PinchGestureRecognizer

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewGesturesPage.xaml:64`
- **Message:** Gesture 'PinchGestureRecognizer' on <AvatarView> was hoisted to stub #gesture_PinchGestureRecognizer.
- **Summary:** Map swipe/pan gestures to explicit MVU messages if needed.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#gesture_PinchGestureRecognizer -> [
    model at: #status putImmutable: 'Pinch gesture recognized'
].
```

## Host / emitter notes

- Dispatch pinch stub from gesture/onTap until pinch host exists.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Source: /Users/vlastik01/FabulousProjects/SampleMAUI/Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/AvatarView/AvatarViewGesturesPage.xaml:64
MAUI type: PinchGestureRecognizer on <AvatarView>
Suggested message: #gesture_PinchGestureRecognizer
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

