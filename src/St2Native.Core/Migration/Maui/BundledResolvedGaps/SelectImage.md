# Migration gap — SelectImage

- **Category:** `Other`
- **Source:** `ImageViewPage` image picker buttons
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#selectImage -> [
    | next name |
    name := (msg at: #value) asString.
    next := model at: #selectedImage putImmutable: name.
    next at: #status putImmutable: name
].
```
