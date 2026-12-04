# Migration gap — SetImageSourceButtonClicked

- **Category:** `Views`
- **Source:** `AvatarViewImagesPage` `SetImageSourceButtonClicked`
- **Status:** Resolved — set delayed AvatarView `source:` from `avatar_icon.png`.

## Implemented Smalltalk

```smalltalk
"In init:"
#delayedSource -> ''.

"In update:model:"
#setImageSourceButtonClicked -> [
    (model at: #delayedSource putImmutable: 'avatar_icon.png')
        at: #status putImmutable: 'Image Source'
].
```

Wire the delayed AvatarView `source: (model at: #delayedSource)`.
