# Migration gap — PlayClicked

- **Category:** `Other`
- **Source:** `MediaElementPage` playback controls
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#playClicked -> [
    | next |
    next := model at: #isPlaying putImmutable: true.
    next at: #status putImmutable: 'Playing'
].

#pauseClicked -> [
    | next |
    next := model at: #isPlaying putImmutable: false.
    next at: #status putImmutable: 'Paused'
].

#stopClicked -> [
    | next |
    next := model at: #isPlaying putImmutable: false.
    next := next at: #position putImmutable: '0:00'.
    next at: #status putImmutable: 'Stopped'
].

#muteClicked -> [
    | next muted |
    muted := ((model at: #shouldMute) == true) not.
    next := model at: #shouldMute putImmutable: muted.
    next at: #status putImmutable: (muted ifTrue: [ 'Muted' ] ifFalse: [ 'Unmuted' ])
].
```

## Host / emitter notes

- Live tracks `#isPlaying` / `#volume` / `#playbackSpeed` without a real media host.
