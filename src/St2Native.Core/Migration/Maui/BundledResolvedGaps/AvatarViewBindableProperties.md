# Migration gap — AvatarViewBindableProperties

- **Category:** `Views`
- **Source:** `AvatarViewBindablePropertiesPage` CollectionView of bound `AvatarView`s
- **Message:** Empty `#avatarList` + ListView string rows left the Live page blank.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#avatarList -> #(
    #{ #text -> 'SW'. #source -> 'https://aka.ms/campus.jpg'. #borderColor -> 'Red'. #cornerRadius -> 32 }
    #{ #text -> 'ZS'. #source -> 'avatar_icon.png'. #borderColor -> 'Yellow'. #cornerRadius -> 32 }
    #{ #text -> 'SW'. #backgroundColor -> 'Green'. #cornerRadius -> '16,16,0,0' }
    #{ #text -> 'SL'. #backgroundColor -> 'Black'. #borderWidth -> 0. #cornerRadius -> '0,0,16,16' }
    #{ #text -> 'Michelle Rodriguez'. #backgroundColor -> 'Gray'. #cornerRadius -> '16,0,16,0' }
).

add: (AvatarView new
    text: 'SW';
    textColor: 'Yellow';
    backgroundColor: 'Green';
    borderWidth: 3;
    width: 48;
    height: 64;
    cornerRadius: '16,16,0,0';
    borderColor: 'Pink';
    bold: true;
    yourself).
```

## Host / emitter notes

- `AvatarView` supports image **or** initials `text:` when `source:` is empty.
- Respect `borderWidth: 0`; solid stroke uses `BorderBrush`/`BorderThickness`.
- Prefer declarative `AvatarView` stack over empty `ListView` for this sample (CollectionView ItemTemplate).
