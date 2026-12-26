"Migrated from MAUI SnackbarPage.xaml + SnackbarPage.xaml.cs (code-behind Show/Dismiss)"
SmalltalkMVUApp subclass: #SnackbarPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

SnackbarPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #status -> ''.
        #snackbarShown -> false.
        #snackbarText -> ''.
        #snackbarKind -> #none.
        #customButtonText -> 'Display Custom Snackbar'.
        #isModalOpen -> false.
        #isClosingModal -> false
    }
]



SnackbarPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    "Wrap so AppShellApp can forward the timed msg into this sample."
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



SnackbarPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #displayDefaultSnackbarButtonClicked -> [
            next := model.
            next := next at: #snackbarShown putImmutable: true.
            next := next at: #snackbarKind putImmutable: #default.
            next := next at: #snackbarText putImmutable: 'This is a Snackbar.\nIt will disappear in 3 seconds.\nOr click OK to dismiss immediately'.
            next := next at: #status putImmutable: 'Snackbar shown. Snackbar.IsShown=True'.
            next withCmd: (self sampleDelay: 3000 key: #snackbarAuto msg: #snackbarTimedOut)
        ].
        #displayCustomSnackbarAnchoredToButtonClicked -> [
            ((model at: #customButtonText) asString = 'Display Custom Snackbar') ifTrue: [
                next := model.
                next := next at: #snackbarShown putImmutable: true.
                next := next at: #snackbarKind putImmutable: #custom.
                next := next at: #snackbarText putImmutable: 'This is a customized Snackbar'.
                next := next at: #customButtonText putImmutable: 'Dismiss Custom Snackbar'.
                next := next at: #status putImmutable: 'Snackbar shown. Snackbar.IsShown=True'.
                ^ next withCmd: (self sampleDelay: 5000 key: #snackbarAuto msg: #snackbarTimedOut)
            ].
            next := model.
            next := next at: #snackbarShown putImmutable: false.
            next := next at: #snackbarKind putImmutable: #none.
            next := next at: #snackbarText putImmutable: ''.
            next := next at: #customButtonText putImmutable: 'Display Custom Snackbar'.
            next := next at: #status putImmutable: 'Snackbar dismissed. Snackbar.IsShown=False'.
            next withCmd: (Cmd cancel: #snackbarAuto)
        ].
        #displaySnackbarInModalButtonClicked -> [
            next := model.
            next := next at: #isModalOpen putImmutable: true.
            next := next at: #isClosingModal putImmutable: false.
            next := next at: #snackbarShown putImmutable: false.
            next := next at: #snackbarKind putImmutable: #none.
            next := next at: #snackbarText putImmutable: ''.
            next := next at: #customButtonText putImmutable: 'Display Custom Snackbar'.
            next := next at: #status putImmutable: ''.
            next withCmd: (Cmd batch: #( (Cmd cancel: #snackbarAuto) (Cmd animate: #snackbarModalSheet) ))
        ].
        #closeModal -> [
            next := model.
            next := next at: #isClosingModal putImmutable: true.
            next withCmd: (Cmd batch: #(
                (Cmd cancel: #snackbarAuto)
                (Cmd animate: #snackbarModalSheet)
                (self sampleDelay: 220 key: #snackbarClose msg: #finishCloseModal)
            ))
        ].
        #finishCloseModal -> [
            next := model.
            next := next at: #isModalOpen putImmutable: false.
            next := next at: #isClosingModal putImmutable: false.
            next := next at: #snackbarShown putImmutable: false.
            next := next at: #snackbarKind putImmutable: #none.
            next := next at: #snackbarText putImmutable: ''.
            next at: #status putImmutable: ''
        ].
        #displayModalSnackbar -> [
            next := model.
            next := next at: #snackbarShown putImmutable: true.
            next := next at: #snackbarKind putImmutable: #modal.
            next := next at: #snackbarText putImmutable: 'On Android, iOS and Mac Catalyst, this Snackbar is anchored to the Display Snackbar button at the bottom of the Page to avoid clipping it at the top of the Page.'.
            next := next at: #status putImmutable: 'Snackbar shown. Snackbar.IsShown=True'.
            next withCmd: (self sampleDelay: 5000 key: #snackbarAuto msg: #snackbarTimedOut)
        ].
        #dismissSnackbar -> [
            next := model.
            next := next at: #snackbarShown putImmutable: false.
            next := next at: #snackbarKind putImmutable: #none.
            next := next at: #snackbarText putImmutable: ''.
            (((model at: #customButtonText) asString = 'Dismiss Custom Snackbar') ifTrue: [
                next := next at: #customButtonText putImmutable: 'Display Custom Snackbar'
            ]).
            next := next at: #status putImmutable: 'Snackbar dismissed. Snackbar.IsShown=False'.
            next withCmd: (Cmd cancel: #snackbarAuto)
        ].
        #snackbarTimedOut -> [
            next := model.
            next := next at: #snackbarShown putImmutable: false.
            next := next at: #snackbarKind putImmutable: #none.
            next := next at: #snackbarText putImmutable: ''.
            (((model at: #customButtonText) asString = 'Dismiss Custom Snackbar') ifTrue: [
                next := next at: #customButtonText putImmutable: 'Display Custom Snackbar'
            ]).
            next at: #status putImmutable: 'Snackbar dismissed. Snackbar.IsShown=False'
        ].
        #_ -> [ model ]
    }
]



SnackbarPageApp >> snackbarChrome: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | snackBg snackFg action |
    (model at: #snackbarShown) ifFalse: [ ^ nil ].
    snackBg := ((model at: #snackbarKind) == #custom) ifTrue: [ '#E53935' ] ifFalse: [ '#323232' ].
    snackFg := ((model at: #snackbarKind) == #custom) ifTrue: [ '#4CAF50' ] ifFalse: [ '#FFFFFF' ].
    action := ((model at: #snackbarKind) == #custom) ifTrue: [ 'Change Color' ] ifFalse: [ 'OK' ].
    ^ Card new
        padding: 12;
        cornerRadius: 10;
        backgroundColor: snackBg;
        add: (HorizontalStack new
            spacing: 12;
            add: (Label new
                text: ((model at: #snackbarText) asString);
                fontSize: 14;
                color: snackFg;
                yourself);
            add: (Button new
                text: action;
                padding: 8;
                cornerRadius: 6;
                backgroundColor: '#424242';
                foregroundColor: (((model at: #snackbarKind) == #custom) ifTrue: [ '#FFEB3B' ] ifFalse: [ '#90CAF9' ]);
                onTap: [ dispatch value: #dismissSnackbar ];
                yourself);
            yourself);
        yourself
]



SnackbarPageApp >> modalBody: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI PushModalAsync stand-in: replaces the page; buttons near bottom; snackbar above them."
    | stack snack |
    stack := VerticalStack new
        spacing: 12;
        padding: 12;
        backgroundColor: '#FFFFFF';
        animationKey: #snackbarModalSheet;
        animate: (((model at: #isClosingModal) == true) ifTrue: [
            #{
                #kind -> #slideDown.
                #to -> 140.
                #ms -> 220
            }
        ] ifFalse: [
            #{
                #kind -> #slideUp.
                #to -> 140.
                #ms -> 220
            }
        ]);
        add: (Card new
            height: 220;
            backgroundColor: '#FFFFFF';
            yourself);
        yourself.
    snack := self snackbarChrome: model dispatch: dispatch.
    (snack == nil) ifFalse: [ stack add: snack ].
    stack add: (Button new
        text: 'Display Snackbar';
        padding: 14;
        cornerRadius: 8;
        backgroundColor: '#1976D2';
        foregroundColor: '#FFFFFF';
        alignment: #center;
        onTap: [ dispatch value: #displayModalSnackbar ];
        yourself).
    stack add: (Button new
        text: 'Back to Snackbar Page';
        padding: 14;
        cornerRadius: 8;
        backgroundColor: '#1976D2';
        foregroundColor: '#FFFFFF';
        alignment: #center;
        onTap: [ dispatch value: #closeModal ];
        yourself).
    ^ stack
]



SnackbarPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | stack snack |
    ((model at: #isModalOpen) == true) ifTrue: [ ^ self modalBody: model dispatch: dispatch ].
    ((model at: #isClosingModal) == true) ifTrue: [ ^ self modalBody: model dispatch: dispatch ].
    stack := VerticalStack new
        spacing: 12;
        padding: 12;
        backgroundColor: '#FFFFFF';
        add: (Label new
            text: 'The Snackbar is a timed alert that appears at the bottom of the screen by default. It is dismissed after a configurable duration of time. Snackbar is fully customizable and can be anchored to any IView.';
            alignment: #start;
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Button new
            text: 'Display Default Snackbar';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #displayDefaultSnackbarButtonClicked ];
            yourself);
        add: (Button new
            text: ((model at: #customButtonText) asString);
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #displayCustomSnackbarAnchoredToButtonClicked ];
            yourself);
        add: (Button new
            text: 'Show Snackbar in Modal Page';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #displaySnackbarInModalButtonClicked ];
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        yourself.
    snack := self snackbarChrome: model dispatch: dispatch.
    (snack == nil) ifFalse: [ stack add: snack ].
    ^ stack
]



"Migrated from MAUI ToastPage.xaml + ToastPage.xaml.cs (code-behind Show)"
SmalltalkMVUApp subclass: #ToastPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ToastPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #toastShown -> false.
        #toastText -> ''.
        #toastFontSize -> 14.
        #isModalOpen -> false.
        #isClosingModal -> false.
        #status -> ''
    }
]



ToastPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



ToastPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #showToastButtonClicked -> [
            next := model.
            next := next at: #toastShown putImmutable: true.
            next := next at: #toastText putImmutable: 'This is a default Toast.'.
            next := next at: #toastFontSize putImmutable: 14.
            next := next at: #status putImmutable: 'Toast shown'.
            next withCmd: (self sampleDelay: 2000 key: #toastAuto msg: #toastTimedOut)
        ].
        #showCustomToastButtonClicked -> [
            next := model.
            next := next at: #toastShown putImmutable: true.
            next := next at: #toastText putImmutable: 'This is a big Toast.'.
            next := next at: #toastFontSize putImmutable: 30.
            next := next at: #status putImmutable: 'Custom toast shown'.
            next withCmd: (self sampleDelay: 3500 key: #toastAuto msg: #toastTimedOut)
        ].
        #displayToastInModalButtonClicked -> [
            next := model.
            next := next at: #isModalOpen putImmutable: true.
            next := next at: #isClosingModal putImmutable: false.
            next := next at: #toastShown putImmutable: false.
            next := next at: #toastText putImmutable: ''.
            next := next at: #status putImmutable: ''.
            next withCmd: (Cmd batch: #( (Cmd cancel: #toastAuto) (Cmd animate: #toastModalSheet) ))
        ].
        #closeModal -> [
            next := model.
            next := next at: #isClosingModal putImmutable: true.
            next withCmd: (Cmd batch: #(
                (Cmd cancel: #toastAuto)
                (Cmd animate: #toastModalSheet)
                (self sampleDelay: 220 key: #toastClose msg: #finishCloseModal)
            ))
        ].
        #finishCloseModal -> [
            next := model.
            next := next at: #isModalOpen putImmutable: false.
            next := next at: #isClosingModal putImmutable: false.
            next := next at: #toastShown putImmutable: false.
            next := next at: #toastText putImmutable: ''.
            next at: #status putImmutable: ''
        ].
        #displayModalToast -> [
            next := model.
            next := next at: #toastShown putImmutable: true.
            next := next at: #toastText putImmutable: 'Toast in a Modal Page'.
            next := next at: #toastFontSize putImmutable: 14.
            next := next at: #status putImmutable: 'Modal toast shown'.
            next withCmd: (self sampleDelay: 2000 key: #toastAuto msg: #toastTimedOut)
        ].
        #toastTimedOut -> [
            next := model at: #toastShown putImmutable: false.
            next := next at: #toastText putImmutable: ''.
            next at: #status putImmutable: 'Toast dismissed'
        ].
        #_ -> [ model ]
    }
]



ToastPageApp >> toastChrome: model [
    <protocol: 'ui-views'>
    (model at: #toastShown) ifFalse: [ ^ nil ].
    ^ Card new
        padding: 14;
        cornerRadius: 24;
        backgroundColor: '#323232';
        add: (Label new
            text: ((model at: #toastText) asString);
            fontSize: (model at: #toastFontSize);
            alignment: #center;
            color: '#FFFFFF';
            yourself);
        yourself
]



ToastPageApp >> modalBody: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | stack toast |
    stack := VerticalStack new
        spacing: 12;
        padding: 12;
        backgroundColor: '#FFFFFF';
        alignment: #center;
        animationKey: #toastModalSheet;
        animate: (((model at: #isClosingModal) == true) ifTrue: [
            #{
                #kind -> #slideDown.
                #to -> 140.
                #ms -> 220
            }
        ] ifFalse: [
            #{
                #kind -> #slideUp.
                #to -> 140.
                #ms -> 220
            }
        ]);
        add: (Button new
            text: 'Display Toast';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #displayModalToast ];
            yourself);
        add: (Label new
            text: 'This is a Modal Page';
            fontSize: 16;
            alignment: #center;
            color: '#1C1C1E';
            yourself);
        add: (Card new
            height: 180;
            backgroundColor: '#FFFFFF';
            yourself);
        yourself.
    toast := self toastChrome: model.
    (toast == nil) ifFalse: [ stack add: toast ].
    stack add: (Button new
        text: 'Back to Toast Page';
        padding: 14;
        cornerRadius: 8;
        backgroundColor: '#1976D2';
        foregroundColor: '#FFFFFF';
        onTap: [ dispatch value: #closeModal ];
        yourself).
    ^ stack
]



ToastPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | stack toast |
    ((model at: #isModalOpen) == true) ifTrue: [ ^ self modalBody: model dispatch: dispatch ].
    ((model at: #isClosingModal) == true) ifTrue: [ ^ self modalBody: model dispatch: dispatch ].
    stack := VerticalStack new
        spacing: 12;
        padding: 12;
        backgroundColor: '#FFFFFF';
        add: (Label new
            text: 'The Toast is a timed alert that appears at the bottom of the screen by default. It is dismissed after a configurable duration of time.';
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Button new
            text: 'Display Toast';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #showToastButtonClicked ];
            yourself);
        add: (Button new
            text: 'Display Custom Toast';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #showCustomToastButtonClicked ];
            yourself);
        add: (Button new
            text: 'Show Toast in Modal Page';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #displayToastInModalButtonClicked ];
            yourself);
        yourself.
    toast := self toastChrome: model.
    (toast == nil) ifFalse: [ stack add: toast ].
    ^ stack
]



"Migrated from MAUI AnimationBehaviorPage.xaml + AnimationBehaviorViewModel"
SmalltalkMVUApp subclass: #AnimationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AnimationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #animateOnTapEnabled -> false.
        #status -> ''
    }
]



AnimationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setAnimateOnTapEnabled -> [ model at: #animateOnTapEnabled putImmutable: (msg at: #value) ].
        #animation -> [ model at: #status putImmutable: 'animation' ].
        #triggerAnimation -> [
            (model at: #status putImmutable: 'Border animation triggered') withCmd: (Cmd animate: #animatedBorder)
        ].
        #_ -> [ model ]
    }
]



AnimationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 24;
            spacing: 15;
            add: (Label new
                text: 'AnimationBehavior is a Behavior that can be attached to any VisualElement, allowing developers to: trigger animations via: ICommand AnimateCommand.
* set AnimateOnTap to add a TapGestureRecognizer to the attached VisualElement
* define an EventName that will trigger the animation
* trigger the animation through the AnimateCommand property';
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            add: (Button new
                text: 'Click this Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                animateOnTap: (Anim scalePulse);
                yourself);
            add: (TextField new
                padding: 16;
                backgroundColor: #transparent;
                placeholder: 'Animate on Focused and Unfocused';
                fontSize: 14;
                foregroundColor: '{AppThemeBinding Light={StaticResource Black}, Dark={StaticResource White}}';
                animateOnFocus: (Anim scaleTo: 1.05 ms: 100);
                animateOnBlur: (Anim scaleTo: 1.0 ms: 100);
                yourself);
            add: (TextField new
                padding: 16;
                backgroundColor: #transparent;
                placeholder: 'Animate on tap';
                fontSize: 14;
                foregroundColor: '{AppThemeBinding Light={StaticResource Black}, Dark={StaticResource White}}';
                animateOnTap: (((model at: #animateOnTapEnabled) == true) ifTrue: [ Anim scalePulse ] ifFalse: [ nil ]);
                yourself);
            add: (HorizontalStack new
                padding: 16;
                spacing: 10;
                add: (Label new
                    text: 'Toggle animate on tap:';
                    alignment: #center;
                    fontSize: 14;
                    color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                    yourself);
                add: (Switch new
                    isOn: (model at: #animateOnTapEnabled);
                    onChange: [ :val |
                        dispatch value: #{
                            #type -> #setAnimateOnTapEnabled.
                            #value -> val
                        }
                    ];
                    foregroundColor: '{AppThemeBinding Light={StaticResource AccentColor}, Dark={StaticResource White}}';
                    yourself);
                yourself);
            add: (Label new
                text: 'Click this Label';
                padding: 16;
                alignment: #center;
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                onTap: [ dispatch value: #animation ];
                animateOnTap: (Anim scalePulse);
                yourself);
            add: (Card new
                padding: 16;
                backgroundColor: 'LightGreen';
                animationKey: #animatedBorder;
                animateOnTap: (Anim fadePulse);
                animate: (Anim fadePulse);
                add: (Label new
                    text: 'Click Inside This Border';
                    alignment: #center;
                    fontSize: 14;
                    color: #black;
                    yourself);
                yourself);
            add: (Button new
                text: 'Animate the Border above';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #triggerAnimation ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI CharactersValidationBehaviorPage.xaml + CharactersValidationBehaviorViewModel"
SmalltalkMVUApp subclass: #CharactersValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

CharactersValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI CharacterType enum order; Picker sheet uses #isPickerOpen / #pickerDraft."
    ^ #{
        #characterTypes -> #(
            'LowercaseLetter'
            'UppercaseLetter'
            'Letter'
            'Digit'
            'Alphanumeric'
            'Whitespace'
            'NonAlphanumericSymbol'
            'LowercaseLatinLetter'
            'UppercaseLatinLetter'
            'LatinLetter'
            'Any'
        ).
        #characterType -> 'Digit'.
        #pickerDraft -> 'Digit'.
        #isPickerOpen -> false.
        #minCount -> '2'.
        #maxCount -> '20'.
        #inputText -> ''.
        #visualStateInput -> ''.
        #entryState -> 'Normal'.
        #visualStateEntryState -> 'Normal'.
        #status -> ''
    }
]



CharactersValidationBehaviorPageApp >> settingsRow: labelText field: field [
    <protocol: 'ui-views'>
    "MAUI 2-column Grid row: label | control (equal columns via fixed label width)."
    ^ DockPanel new
        height: 44;
        horizontalSpacing: 8;
        add: (Label new
            text: labelText;
            dock: #left;
            width: 220;
            alignment: #center;
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: field;
        yourself
]



CharactersValidationBehaviorPageApp >> validateText: text min: minStr max: maxStr type: typeName [
    <protocol: 'mvu-lifecycle'>
    "MAUI CharactersValidationBehavior: count chars matching CharacterType, then min/max."
    | count min max |
    count := text asString countCharacterType: typeName.
    min := minStr asString asInteger.
    max := maxStr asString asInteger.
    (max = 0) ifTrue: [ max := 2147483647 ].
    ^ (count >= min) ifTrue: [ count <= max ] ifFalse: [ false ]
]



CharactersValidationBehaviorPageApp >> stateFor: text model: model [
    <protocol: 'mvu-lifecycle'>
    | valid |
    (((text asString) size) = 0) ifTrue: [ ^ 'Normal' ].
    valid := self validateText: text min: (model at: #minCount) max: (model at: #maxCount) type: (model at: #characterType).
    ^ valid ifTrue: [ 'Valid' ] ifFalse: [ 'Invalid' ]
]



CharactersValidationBehaviorPageApp >> applyValidation: model [
    <protocol: 'mvu-lifecycle'>
    | next |
    next := model at: #entryState putImmutable: (self stateFor: (model at: #inputText) model: model).
    ^ next at: #visualStateEntryState putImmutable: (self stateFor: (model at: #visualStateInput) model: model)
]



CharactersValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next draft |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #openCharacterTypePicker -> [
            next := model at: #pickerDraft putImmutable: (model at: #characterType).
            next at: #isPickerOpen putImmutable: true
        ].
        #selectPickerDraft -> [
            draft := (msg at: #value) asString.
            (draft = ((model at: #pickerDraft) asString)) ifTrue: [ ^ model ].
            model at: #pickerDraft putImmutable: draft
        ].
        #confirmCharacterType -> [
            next := model at: #characterType putImmutable: (model at: #pickerDraft).
            next := next at: #isPickerOpen putImmutable: false.
            self applyValidation: next
        ].
        #closeCharacterTypePicker -> [ model at: #isPickerOpen putImmutable: false ].
        #setMinCount -> [
            (((msg at: #value) asString) = ((model at: #minCount) asString)) ifTrue: [ ^ model ].
            next := model at: #minCount putImmutable: ((msg at: #value) asString).
            self applyValidation: next
        ].
        #setMaxCount -> [
            (((msg at: #value) asString) = ((model at: #maxCount) asString)) ifTrue: [ ^ model ].
            next := model at: #maxCount putImmutable: ((msg at: #value) asString).
            self applyValidation: next
        ].
        #setInputText -> [
            (((msg at: #value) asString) = ((model at: #inputText) asString)) ifTrue: [ ^ model ].
            next := model at: #inputText putImmutable: ((msg at: #value) asString).
            self applyValidation: next
        ].
        #setVisualStateInput -> [
            (((msg at: #value) asString) = ((model at: #visualStateInput) asString)) ifTrue: [ ^ model ].
            next := model at: #visualStateInput putImmutable: ((msg at: #value) asString).
            self applyValidation: next
        ].
        #behavior_CharactersValidationBehavior -> [
            ((msg at: #value) == nil) ifTrue: [ ^ model ].
            (((msg at: #value) asString) = ((model at: #inputText) asString)) ifTrue: [ ^ model ].
            next := model at: #inputText putImmutable: ((msg at: #value) asString).
            self applyValidation: next
        ].
        #_ -> [ model ]
    }
]



CharactersValidationBehaviorPageApp >> tintForState: state [
    <protocol: 'ui-views'>
    ^ state match: #{
        'Valid' -> [ '#008000' ].
        'Invalid' -> [ '#CD5C5C' ].
        #_ -> [ '#1C1C1E' ]
    }
]



CharactersValidationBehaviorPageApp >> characterTypeSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Centered white picker card (hosted inside ModalLayer)."
    ^ Card new
        width: 300;
        backgroundColor: '#FFFFFF';
        cornerRadius: 14;
        padding: 8;
        add: (VerticalStack new
            spacing: 8;
            alignment: #stretch;
            add: (ScrollView new
                height: 280;
                add: (ListView new
                    items: (model at: #characterTypes);
                    selectedItem: (model at: #pickerDraft);
                    spacing: 0;
                    onSelect: [ :item |
                        dispatch value: #{
                            #type -> #selectPickerDraft.
                            #value -> (item asString)
                        }
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Done';
                padding: 14;
                cornerRadius: 10;
                backgroundColor: '#E5E5EA';
                foregroundColor: '#1C1C1E';
                alignment: #stretch;
                onTap: [ dispatch value: #confirmCharacterType ];
                yourself);
            yourself);
        yourself
]



CharactersValidationBehaviorPageApp >> formBody: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | entryTint vsmTint |
    entryTint := self tintForState: (model at: #entryState).
    vsmTint := self tintForState: (model at: #visualStateEntryState).
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 25;
            alignment: #stretch;
            add: (Label new
                text: 'Text color will change accordingly to the style that is configured when an invalid string is entered.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (VerticalStack new
                spacing: 8;
                alignment: #stretch;
                add: (self settingsRow: 'CharacterType' field: (Card new
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #openCharacterTypePicker ];
                    add: (Label new
                        text: ((model at: #characterType) asString);
                        fontSize: 14;
                        color: '#1C1C1E';
                        yourself);
                    yourself));
                add: (self settingsRow: 'MinimumCharacterTypeCount' field: (TextField new
                    text: ((model at: #minCount) asString);
                    backgroundColor: '#FFFFFF';
                    fontSize: 14;
                    foregroundColor: '#1C1C1E';
                    onChange: [ :val |
                        dispatch value: #{
                            #type -> #setMinCount.
                            #value -> val
                        }
                    ];
                    yourself));
                add: (self settingsRow: 'MaximumCharacterTypeCount' field: (TextField new
                    text: ((model at: #maxCount) asString);
                    backgroundColor: '#FFFFFF';
                    fontSize: 14;
                    foregroundColor: '#1C1C1E';
                    onChange: [ :val |
                        dispatch value: #{
                            #type -> #setMaxCount.
                            #value -> val
                        }
                    ];
                    yourself));
                yourself);
            add: (Label new
                text: 'Type characters for validation behavior according to the settings you set upon.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #inputText) asString);
                backgroundColor: '#FFFFFF';
                placeholder: 'Type characters...';
                fontSize: 14;
                foregroundColor: entryTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setInputText.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: 'The same but styling handled by visual state manager.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #visualStateInput) asString);
                backgroundColor: '#FFFFFF';
                placeholder: 'Type characters...';
                fontSize: 14;
                foregroundColor: vsmTint;
                color: vsmTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setVisualStateInput.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        yourself
]



CharactersValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | page |
    page := self formBody: model dispatch: dispatch.
    ((model at: #isPickerOpen) == true) ifFalse: [ ^ page ].
    "Real modal: page stays visible under a gray scrim; outside taps do not dismiss."
    ^ Overlay new
        add: page;
        add: (ModalLayer new
            backgroundColor: '#66000000';
            add: (self characterTypeSheet: model dispatch: dispatch);
            yourself);
        yourself
]



"Migrated from MAUI EmailValidationBehaviorPage.xaml + EmailValidationBehaviorViewModel"
SmalltalkMVUApp subclass: #EmailValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

EmailValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI EmailValidationBehavior Flags=ValidateOnValueChanged DecorationsFlags=Trim."
    ^ #{
        #emailText -> ''.
        #isValid -> false.
        #status -> ''
    }
]



EmailValidationBehaviorPageApp >> applyEmailValidation: model [
    <protocol: 'mvu-lifecycle'>
    | text valid next |
    text := ((model at: #emailText) asString) trimmed.
    valid := text isValidEmail.
    next := model at: #isValid putImmutable: valid.
    ^ next at: #status putImmutable: (valid ifTrue: [ 'Valid email' ] ifFalse: [ 'Invalid Email' ])
]



EmailValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #behavior_EmailValidationBehavior -> [
            (((msg at: #value) asString) = ((model at: #emailText) asString)) ifTrue: [ ^ model ].
            next := model at: #emailText putImmutable: ((msg at: #value) asString).
            self applyEmailValidation: next
        ].
        #_ -> [ model ]
    }
]



EmailValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | tint errLabel |
    tint := ((model at: #isValid) == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ].
    errLabel := ((model at: #isValid) == true) ifTrue: [
        Label new
            text: '';
            fontSize: 25;
            yourself
    ] ifFalse: [
        Label new
            text: 'Invalid Email';
            alignment: #start;
            fontSize: 25;
            color: #red;
            yourself
    ].
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 24;
            alignment: #start;
            add: (Label new
                text: 'The EmailValidationBehavior is a behavior that allows users to determine whether or not text input is a valid e-mail address.';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Text color will change accordingly to the style that is configured when a invalid value (email address) is entered.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #emailText) asString);
                backgroundColor: #transparent;
                alignment: #stretch;
                placeholder: 'Email';
                fontSize: 14;
                foregroundColor: tint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #behavior_EmailValidationBehavior.
                        #value -> val
                    }
                ];
                yourself);
            add: errLabel;
            yourself);
        yourself
]



"Migrated from MAUI EventToCommandBehaviorPage.xaml + EventToCommandBehaviorViewModel"
SmalltalkMVUApp subclass: #EventToCommandBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

EventToCommandBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #clickCount -> 0 }
]



EventToCommandBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #increment -> [ model at: #clickCount putImmutable: ((model at: #clickCount) + 1) ].
        #incrementWithArgs -> [ model at: #clickCount putImmutable: ((model at: #clickCount) + 1) ].
        #_ -> [ model ]
    }
]



EventToCommandBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 20;
            add: (Label new
                text: 'The EventToCommandBehavior is a behavior that allows the user to invoke an  ICommand through an event. It is designed to associate Commands to events exposed by controls that were not designed to support Commands. It allows you to map any arbitrary event on a control to a Command.';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'This sample demonstrates how to use EventToCommandBehavior. Both buttons observe their Clicked event: the first triggers IncrementCommand, the second triggers IncrementWithArgsCommand and passes the EventArgs.';
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            add: (Label new
                text: ((model at: #clickCount) asString , ' clicks');
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            add: (Button new
                text: 'Increment (No Args)';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: #white;
                alignment: #stretch;
                onTap: [ dispatch value: #increment ];
                yourself);
            add: (Button new
                text: 'Increment (Pass EventArgs)';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: #white;
                alignment: #stretch;
                onTap: [ dispatch value: #incrementWithArgs ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI IconTintColorBehaviorPage.xaml + IconTintColorBehaviorViewModel"
SmalltalkMVUApp subclass: #IconTintColorBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IconTintColorBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI IconTintColorBehaviorViewModel defaults."
    ^ #{
        #toggleableImageSource -> 'shield.png'.
        #toggleableIconTintColor -> ''.
        #buttonTintOn -> false.
        #status -> ''
    }
]



IconTintColorBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next src current color label |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #toggleImageButton -> [
            src := (model at: #toggleableImageSource) asString.
            src := (src = 'dotnet_bot.png') ifTrue: [ 'shield.png' ] ifFalse: [ 'dotnet_bot.png' ].
            next := model at: #toggleableImageSource putImmutable: src.
            next at: #status putImmutable: ('Image ' , src)
        ].
        #changeColor -> [
            current := (model at: #toggleableIconTintColor) asString.
            color := current match: #{
                '' -> [ '#FF0000' ].
                '#FF0000' -> [ '#008000' ].
                '#008000' -> [ '' ].
                'Red' -> [ '#008000' ].
                'Green' -> [ '' ].
                #_ -> [ '#FF0000' ]
            }.
            label := (color = '') ifTrue: [ 'Tint cleared' ] ifFalse: [ 'Tint ' , color ].
            next := model at: #toggleableIconTintColor putImmutable: color.
            next at: #status putImmutable: label
        ].
        #handleButtonClicked -> [
            next := model at: #buttonTintOn putImmutable: (((model at: #buttonTintOn) == true) not).
            next at: #status putImmutable: (((next at: #buttonTintOn) == true) ifTrue: [ 'Button tint on' ] ifFalse: [ 'Button tint off' ])
        ].
        #_ -> [ model ]
    }
]



IconTintColorBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI page is a 3-column *,*,* Grid — DockPanel equalChildren: spreads each icon row."
    | tint src btnTint |
    tint := (model at: #toggleableIconTintColor) asString.
    src := (model at: #toggleableImageSource) asString.
    btnTint := ((model at: #buttonTintOn) == true) ifTrue: [ '#FF0000' ] ifFalse: [ '' ].
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 20;
            padding: 20;
            alignment: #stretch;
            add: (Label new
                text: 'With the IconTintColorBehavior you set the tint color of an image. This behavior works on the Image and ImageButton controls and is implemented for the Android, iOS, maccatalyst and Windows platforms.';
                alignment: #center;
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'Image control';
                alignment: #center;
                fontSize: 18;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (DockPanel new
                equalChildren: true;
                spacing: 8;
                add: (Image new
                    source: 'shield.png';
                    width: 56;
                    height: 56;
                    alignment: #center;
                    yourself);
                add: (Image new
                    source: 'shield.png';
                    width: 56;
                    height: 56;
                    tintColor: '#FF0000';
                    alignment: #center;
                    yourself);
                add: (Image new
                    source: 'shield.png';
                    width: 56;
                    height: 56;
                    tintColor: '#008000';
                    alignment: #center;
                    yourself);
                yourself);
            add: (Label new
                text: 'ImageButton control';
                alignment: #center;
                fontSize: 18;
                bold;
                color: '#1C1C1E';
                yourself);
            "MAUI ImageButton row: col1 toggles its Source; col2 cycles shared TintColor (tints col1+col2 images)."
            add: (DockPanel new
                equalChildren: true;
                spacing: 8;
                add: (Button new
                    text: '';
                    imageSource: 'shield.png';
                    imageWidth: 56;
                    imageHeight: 56;
                    backgroundColor: #transparent;
                    borderThickness: 0;
                    padding: 6;
                    alignment: #center;
                    yourself);
                add: (Button new
                    text: '';
                    imageSource: src;
                    imageWidth: 56;
                    imageHeight: 56;
                    tintColor: ((tint = '') ifTrue: [ nil ] ifFalse: [ tint ]);
                    backgroundColor: #transparent;
                    borderThickness: 0;
                    padding: 6;
                    alignment: #center;
                    onTap: [ dispatch value: #toggleImageButton ];
                    yourself);
                add: (Button new
                    text: '';
                    imageSource: 'shield.png';
                    imageWidth: 56;
                    imageHeight: 56;
                    tintColor: ((tint = '') ifTrue: [ nil ] ifFalse: [ tint ]);
                    backgroundColor: #transparent;
                    borderThickness: 0;
                    padding: 6;
                    alignment: #center;
                    onTap: [ dispatch value: #changeColor ];
                    yourself);
                yourself);
            add: (DockPanel new
                equalChildren: true;
                spacing: 8;
                add: (Label new
                    text: '';
                    yourself);
                add: (Label new
                    text: 'This ImageButton uses Bindings to change the ImageSource. Click it!';
                    alignment: #center;
                    fontSize: 8;
                    italic;
                    color: '#1C1C1E';
                    yourself);
                add: (Label new
                    text: 'This ImageButton uses Bindings to change the TintColor. Click it!';
                    alignment: #center;
                    fontSize: 8;
                    italic;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (Label new
                text: 'Image control with UriImageSource';
                alignment: #center;
                fontSize: 18;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (DockPanel new
                equalChildren: true;
                spacing: 8;
                add: (Image new
                    source: 'https://api.nuget.org/v3-flatcontainer/communitytoolkit.maui/9.0.1/icon';
                    width: 60;
                    height: 60;
                    tintColor: '#FF0000';
                    alignment: #center;
                    yourself);
                add: (Image new
                    source: 'https://user-images.githubusercontent.com/13558917/137551073-ac8958bf-83e3-4ae3-8623-4db6dce49d02.png';
                    width: 60;
                    height: 60;
                    tintColor: '#008000';
                    alignment: #center;
                    yourself);
                add: (Label new
                    text: '.NET MAUI cannot show an SVG from a URL here yet (dotnet/maui#10050)';
                    alignment: #center;
                    fontSize: 10;
                    italic;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (Label new
                text: 'Button with Image';
                alignment: #center;
                fontSize: 18;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Button new
                text: 'Button with Image';
                imageSource: 'https://api.nuget.org/v3-flatcontainer/communitytoolkit.maui/9.0.1/icon';
                tintColor: btnTint;
                padding: 14;
                cornerRadius: 8;
                width: 350;
                height: 110;
                alignment: #center;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #handleButtonClicked ];
                yourself);
            add: (Label new
                text: 'Clicking this Button adds/removes the TintColorBehavior for its icon. Click it!';
                alignment: #center;
                fontSize: 8;
                italic;
                color: '#1C1C1E';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MaskedBehaviorPage.xaml + MaskedBehaviorViewModel"
SmalltalkMVUApp subclass: #MaskedBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MaskedBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI MaskedBehaviorPage — one Entry per mask pattern."
    ^ #{
        #sortXx -> ''.
        #sortAa -> ''.
        #card -> ''.
        #date -> ''.
        #time -> ''.
        #ssn -> ''.
        #phone -> ''.
        #status -> ''
    }
]



MaskedBehaviorPageApp >> setMasked: key mask: maskString unmasked: ch msg: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | raw masked |
    raw := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    masked := (ch asString size = 0) ifTrue: [ raw applyInputMask: maskString ] ifFalse: [ raw applyInputMask: maskString unmaskedCharacter: ch ].
    (masked = ((model at: key) asString)) ifTrue: [ ^ model ].
    ^ (model at: key putImmutable: masked) at: #status putImmutable: ('Masked: ' , masked)
]



MaskedBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setSortXx -> [
            self setMasked: #sortXx mask: 'XX-XX-XX' unmasked: 'X' msg: msg model: model
        ].
        #setSortAa -> [
            self setMasked: #sortAa mask: 'AA-AA-AA' unmasked: 'A' msg: msg model: model
        ].
        #setCard -> [
            self setMasked: #card mask: 'XXXX XXXX XXXX XXXX' unmasked: 'X' msg: msg model: model
        ].
        #setDate -> [
            self setMasked: #date mask: 'XX/XX/XXXX' unmasked: 'X' msg: msg model: model
        ].
        #setTime -> [ self setMasked: #time mask: 'XX:XX' unmasked: 'X' msg: msg model: model ].
        #setSsn -> [
            self setMasked: #ssn mask: 'XXX-XX-XXXX' unmasked: 'X' msg: msg model: model
        ].
        #setPhone -> [
            self setMasked: #phone mask: '(XXX) XXX-XXXX' unmasked: 'X' msg: msg model: model
        ].
        #behavior_MaskedBehavior -> [
            self setMasked: #sortXx mask: 'XX-XX-XX' unmasked: 'X' msg: msg model: model
        ].
        #_ -> [ model ]
    }
]



MaskedBehaviorPageApp >> exampleLabel: text [
    <protocol: 'ui-views'>
    "MAUI hint under each Entry (Padding 10,0,10,50 FontSize 8)."
    ^ Label new
        text: text;
        padding: 10;
        fontSize: 12;
        color: '#6C6C70';
        yourself
]



MaskedBehaviorPageApp >> maskedEntry: textKey placeholder: ph model: model dispatch: dispatch msg: msgType [
    <protocol: 'ui-views'>
    ^ TextField new
        text: ((model at: textKey) asString);
        placeholder: ph;
        backgroundColor: '#FFFFFF';
        fontSize: 14;
        foregroundColor: '#1C1C1E';
        onChange: [ :val |
            dispatch value: #{
                #type -> msgType.
                #value -> val
            }
        ];
        yourself
]



MaskedBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 8;
            alignment: #stretch;
            add: (Label new
                text: 'The MaskedBehavior is a behavior that allows the user to define an input mask for data entry. Adding this behavior to an InputView (i.e. Entry) control will force the user to only input values matching a given mask. Examples of its usage include input of a credit card number or a phone number.';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (self maskedEntry: #sortXx placeholder: 'XX-XX-XX' model: model dispatch: dispatch msg: #setSortXx);
            add: (self exampleLabel: 'e.g. Sort code ''XX-XX-XX''');
            add: (self maskedEntry: #sortAa placeholder: 'AA-AA-AA' model: model dispatch: dispatch msg: #setSortAa);
            add: (self exampleLabel: 'e.g. Sort code ''AA-AA-AA''');
            add: (self maskedEntry: #card placeholder: 'XXXX XXXX XXXX XXXX' model: model dispatch: dispatch msg: #setCard);
            add: (self exampleLabel: 'e.g. Credit Card Number ''XXXX XXXX XXXX XXXX''');
            add: (self maskedEntry: #date placeholder: 'dd/mm/yyyy' model: model dispatch: dispatch msg: #setDate);
            add: (self exampleLabel: 'e.g. Date ''XX/XX/XXXX''');
            add: (self maskedEntry: #time placeholder: 'hh:mm' model: model dispatch: dispatch msg: #setTime);
            add: (self exampleLabel: 'e.g. Time ''XX:XX''');
            add: (self maskedEntry: #ssn placeholder: 'XXX-XX-XXXX' model: model dispatch: dispatch msg: #setSsn);
            add: (self exampleLabel: 'e.g. Social Security Number ''XXX-XX-XXXX''');
            add: (self maskedEntry: #phone placeholder: '(XXX) XXX-XXXX' model: model dispatch: dispatch msg: #setPhone);
            add: (self exampleLabel: 'e.g. Phone Number ''(XXX) XXX-XXXX''');
            yourself);
        yourself
]



"Migrated from MAUI MaxLengthReachedBehaviorPage.xaml + MaxLengthReachedBehaviorViewModel"
SmalltalkMVUApp subclass: #MaxLengthReachedBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MaxLengthReachedBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #commandExecutionText -> ''.
        #status -> ''.
        #maxLength -> 10.
        #value -> ''.
        #shouldDismissKeyboard -> false
    }
]



MaxLengthReachedBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #maxLengthReached -> [
            | next line text |
            text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
            line := ('MaxLength reached with value: ' , text) , '.'.
            next := model at: #commandExecutionText putImmutable: ((line , ' ') , ((model at: #commandExecutionText) asString)).
            next at: #status putImmutable: 'MaxLengthReached'
        ].
        #behavior_MaxLengthReachedBehavior -> [
            | next |
            next := model at: #status putImmutable: 'MaxLengthReachedBehavior validated'.
            next at: #isValid putImmutable: true
        ].
        #incMaxLength -> [
            | next n |
            n := ((model at: #maxLength) asNumber asInteger) + 1.
            (n > 40) ifTrue: [ n := 40 ].
            next := model at: #maxLength putImmutable: n.
            next at: #status putImmutable: ('MaxLength ' , (n asString))
        ].
        #decMaxLength -> [
            | next n |
            n := ((model at: #maxLength) asNumber asInteger) - 1.
            (n < 1) ifTrue: [ n := 1 ].
            next := model at: #maxLength putImmutable: n.
            next at: #status putImmutable: ('MaxLength ' , (n asString))
        ].
        #setShouldDismissKeyboard -> [ model at: #shouldDismissKeyboard putImmutable: (msg at: #value) ].
        #setValue -> [
            | next text max |
            text := (msg at: #value) asString.
            max := (model at: #maxLength) asNumber asInteger.
            next := model at: #value putImmutable: text.
            (text size >= max) ifTrue: [
                next := next at: #commandExecutionText putImmutable: ((('MaxLength reached with value: ' , text) , '. ') , ((model at: #commandExecutionText) asString)).
                ^ next at: #status putImmutable: 'MaxLengthReached'
            ].
            next at: #status putImmutable: ('Length ' , ((text size) asString))
        ].
        #_ -> [ model ]
    }
]



MaxLengthReachedBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 20;
            add: (Label new
                text: 'The MaxLengthReachedBehavior is a behavior that allows the user to trigger an action when a user has reached the maximum length allowed on an InputView. It can either trigger a ICommand or an event depending on the user''s preferred scenario.';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'When the MaxLength on an Entry field has been reached, any configured EventHandler gets invoked and a Command gets Executed.';
                padding: 20;
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            add: (Card new
                padding: 20;
                add: (VerticalStack new
                    spacing: 24;
                    add: (HorizontalStack new
                        spacing: 8;
                        add: (Label new
                            text: ('MaxLength setting on Entry field: ' , ((model at: #maxLength) asString));
                            alignment: #end;
                            fontSize: 14;
                            color: '#1C1C1E';
                            yourself);
                        add: (HorizontalStack new
                            spacing: 8;
                            add: (Button new
                                text: '−';
                                padding: 8;
                                cornerRadius: 6;
                                backgroundColor: '#1976D2';
                                foregroundColor: '#FFFFFF';
                                onTap: [ dispatch value: #decMaxLength ];
                                yourself);
                            add: (Label new
                                text: ((model at: #maxLength) asString);
                                yourself);
                            add: (Button new
                                text: '+';
                                padding: 8;
                                cornerRadius: 6;
                                backgroundColor: '#1976D2';
                                foregroundColor: '#FFFFFF';
                                onTap: [ dispatch value: #incMaxLength ];
                                yourself);
                            yourself);
                        yourself);
                    add: (HorizontalStack new
                        spacing: 8;
                        add: (Label new
                            text: 'Should dismiss keyboard automatically';
                            alignment: #end;
                            fontSize: 14;
                            color: '#1C1C1E';
                            yourself);
                        add: (Switch new
                            isOn: (model at: #shouldDismissKeyboard);
                            alignment: #start;
                            onChange: [ :val |
                                dispatch value: #{
                                    #type -> #setShouldDismissKeyboard.
                                    #value -> val
                                }
                            ];
                            yourself);
                        yourself);
                    yourself);
                yourself);
            add: (Label new
                text: 'When the MaxLength of the first Entry has been reached, the focus will be set to the next Entry field.';
                padding: 20;
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            add: (TextField new
                padding: 20;
                text: ((model at: #value) asString);
                backgroundColor: '#FAFAFA';
                placeholder: 'Start typing until MaxLength is reached...';
                fontSize: 14;
                foregroundColor: '#000000';
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setValue.
                        #value -> val
                    }
                ];
                yourself);
            add: (TextField new
                padding: 20;
                backgroundColor: '#FAFAFA';
                placeholder: 'This Entry will then get focus...';
                fontSize: 14;
                foregroundColor: '#000000';
                yourself);
            add: (Label new
                text: 'When the MaxLength of this Entry is reached, a Command is executed. Below are all Command executions shown.';
                padding: 20;
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ((model at: #commandExecutionText) asString);
                padding: 20;
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                padding: 20;
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MultiValidationBehaviorPage.xaml + MultiValidationBehaviorViewModel"
SmalltalkMVUApp subclass: #MultiValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MultiValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI MultiValidationBehaviorPage — number (−10…5) + password rules."
    ^ #{
        #numberText -> ''.
        #passwordText -> ''.
        #errors0 -> ''.
        #digitOk -> false.
        #upperOk -> false.
        #symbolOk -> false.
        #lengthOk -> false.
        #numberValid -> false.
        #passwordValid -> false.
        #status -> ''
    }
]



MultiValidationBehaviorPageApp >> numberError: text [
    <protocol: 'mvu-lifecycle'>
    "MAUI Errors[0]: NaN, then Min: -10, then Max: 5."
    | n |
    (((text asString) size) = 0) ifTrue: [ ^ '' ].
    n := (text asString) tryParseFloat.
    (n == nil) ifTrue: [ ^ 'NaN' ].
    (n < -10) ifTrue: [ ^ 'Min: -10' ].
    (n > 5) ifTrue: [ ^ 'Max: 5' ].
    ^ ''
]



MultiValidationBehaviorPageApp >> applyNumber: model [
    <protocol: 'mvu-lifecycle'>
    | text err next |
    text := (model at: #numberText) asString.
    err := self numberError: text.
    next := model at: #errors0 putImmutable: err.
    ^ next at: #numberValid putImmutable: ((text size = 0) ifTrue: [ false ] ifFalse: [ err = '' ])
]



MultiValidationBehaviorPageApp >> applyPassword: model [
    <protocol: 'mvu-lifecycle'>
    | text next digitOk upperOk symbolOk lengthOk allOk |
    text := (model at: #passwordText) asString.
    digitOk := (text countCharacterType: 'Digit') >= 1.
    upperOk := (text countCharacterType: 'UppercaseLetter') >= 1.
    symbolOk := (text countCharacterType: 'NonAlphanumericSymbol') >= 1.
    lengthOk := (text countCharacterType: 'Any') >= 8.
    allOk := digitOk and: [ upperOk and: [ symbolOk and: [ lengthOk ] ] ].
    next := model at: #digitOk putImmutable: digitOk.
    next := next at: #upperOk putImmutable: upperOk.
    next := next at: #symbolOk putImmutable: symbolOk.
    next := next at: #lengthOk putImmutable: lengthOk.
    ^ next at: #passwordValid putImmutable: allOk
]



MultiValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setNumberText -> [
            (((msg at: #value) asString) = ((model at: #numberText) asString)) ifTrue: [ ^ model ].
            next := model at: #numberText putImmutable: ((msg at: #value) asString).
            next := self applyNumber: next.
            next at: #status putImmutable: (((next at: #errors0) asString size = 0) ifTrue: [ 'Number ok' ] ifFalse: [ (next at: #errors0) asString ])
        ].
        #setPasswordText -> [
            (((msg at: #value) asString) = ((model at: #passwordText) asString)) ifTrue: [ ^ model ].
            next := model at: #passwordText putImmutable: ((msg at: #value) asString).
            next := self applyPassword: next.
            next at: #status putImmutable: (((next at: #passwordValid) == true) ifTrue: [ 'Password valid' ] ifFalse: [ 'Password invalid' ])
        ].
        #behavior_MultiValidationBehavior -> [
            next := model at: #numberText putImmutable: (((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ]).
            self applyNumber: next
        ].
        #_ -> [ model ]
    }
]



MultiValidationBehaviorPageApp >> boolLabel: flag text: suffix [
    <protocol: 'ui-views'>
    | ok color |
    ok := flag == true.
    color := ok ifTrue: [ '#1C1C1E' ] ifFalse: [ '#CD5C5C' ].
    ^ Label new
        text: (((ok ifTrue: [ 'True' ] ifFalse: [ 'False' ]) , ' : ') , suffix);
        fontSize: 14;
        color: color;
        yourself
]



MultiValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | numTint pwdTint |
    numTint := ((model at: #numberText) asString size = 0) ifTrue: [ '#1C1C1E' ] ifFalse: [
        (((model at: #numberValid) == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ])
    ].
    pwdTint := ((model at: #passwordText) asString size = 0) ifTrue: [ '#1C1C1E' ] ifFalse: [
        (((model at: #passwordValid) == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ])
    ].
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 50;
            alignment: #stretch;
            add: (Label new
                text: 'The MultiValidationBehavior is a behavior that allows the user to combine multiple validators to validate text input depending on specified parameters. For example, an Entry control can be styled differently depending on whether a valid or an invalid text input is provided. By allowing the user to chain multiple existing validators together, it offers a high degree of customizability when it comes to validation. Additional properties handling validation are inherited from ValidationBehavior';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Number validation : -10 to 5';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (TextField new
                text: ((model at: #numberText) asString);
                placeholder: 'Number';
                backgroundColor: '#FFFFFF';
                fontSize: 14;
                foregroundColor: numTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setNumberText.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: ((model at: #errors0) asString);
                height: 30;
                fontSize: 14;
                color: '#CD5C5C';
                yourself);
            add: (Label new
                text: 'Password validation';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #passwordText) asString);
                placeholder: 'Password';
                isPassword: true;
                backgroundColor: '#FFFFFF';
                fontSize: 14;
                foregroundColor: pwdTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setPasswordText.
                        #value -> val
                    }
                ];
                yourself);
            add: (VerticalStack new
                spacing: 0;
                add: (self boolLabel: (model at: #digitOk) text: 'at least 1 digit');
                add: (self boolLabel: (model at: #upperOk) text: 'at least 1 upper');
                add: (self boolLabel: (model at: #symbolOk) text: 'at least 1 symbol');
                add: (self boolLabel: (model at: #lengthOk) text: 'at least 8 char');
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI NumericValidationBehaviorPage.xaml + NumericValidationBehaviorViewModel"
SmalltalkMVUApp subclass: #NumericValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

NumericValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI NumericValidationBehaviorPage — SafeEntry + IntervalEntry."
    ^ #{
        #numberText -> ''.
        #intervalText -> ''.
        #numberValid -> false.
        #intervalValid -> false.
        #status -> ''
    }
]



NumericValidationBehaviorPageApp >> isValidNumber: text min: min max: max maxDecimals: maxDec interval: intervalOrNil [
    <protocol: 'mvu-lifecycle'>
    "Mirrors NumericValidationBehavior ValidateAsync (trim, parse, range, decimals, interval)."
    | n places |
    (((text asString) size) = 0) ifTrue: [ ^ false ].
    n := (text asString) tryParseFloat.
    (n == nil) ifTrue: [ ^ false ].
    (n < min) ifTrue: [ ^ false ].
    (n > max) ifTrue: [ ^ false ].
    (maxDec >= 0) ifTrue: [
        places := (text asString) decimalPlaceCount.
        (places > maxDec) ifTrue: [ ^ false ]
    ].
    (intervalOrNil == nil) ifFalse: [ ((n isMultipleOf: intervalOrNil) == true) ifFalse: [ ^ false ] ].
    ^ true
]



NumericValidationBehaviorPageApp >> applyNumber: model [
    <protocol: 'mvu-lifecycle'>
    | text valid |
    text := (model at: #numberText) asString.
    valid := self isValidNumber: text min: 1.0 max: 100.0 maxDecimals: 2 interval: nil.
    ^ model at: #numberValid putImmutable: valid
]



NumericValidationBehaviorPageApp >> applyInterval: model [
    <protocol: 'mvu-lifecycle'>
    | text valid |
    text := (model at: #intervalText) asString.
    valid := self isValidNumber: text min: 0.0 max: 100.0 maxDecimals: -1 interval: 5.0.
    ^ model at: #intervalValid putImmutable: valid
]



NumericValidationBehaviorPageApp >> tintFor: text valid: validFlag [
    <protocol: 'ui-views'>
    (((text asString) size) = 0) ifTrue: [ ^ '#1C1C1E' ].
    ^ ((validFlag == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ])
]



NumericValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setNumberText -> [
            (((msg at: #value) asString) = ((model at: #numberText) asString)) ifTrue: [ ^ model ].
            next := model at: #numberText putImmutable: ((msg at: #value) asString).
            next := self applyNumber: next.
            next at: #status putImmutable: (((next at: #numberValid) == true) ifTrue: [ 'Valid number' ] ifFalse: [ 'Invalid number' ])
        ].
        #setIntervalText -> [
            (((msg at: #value) asString) = ((model at: #intervalText) asString)) ifTrue: [ ^ model ].
            next := model at: #intervalText putImmutable: ((msg at: #value) asString).
            next := self applyInterval: next.
            next at: #status putImmutable: (((next at: #intervalValid) == true) ifTrue: [ 'Valid multiple of 5' ] ifFalse: [ 'Invalid multiple' ])
        ].
        #setSafeEntryValue -> [
            "MAUI SafeEntry.Text := null — empty is invalid."
            next := model at: #numberText putImmutable: ''.
            next := self applyNumber: next.
            next at: #status putImmutable: 'Text set to null: invalid for NumericValidationBehavior'
        ].
        #behavior_NumericValidationBehavior -> [
            next := model at: #numberText putImmutable: (((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ]).
            self applyNumber: next
        ].
        #_ -> [ model ]
    }
]



NumericValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | numTint intTint |
    numTint := self tintFor: (model at: #numberText) valid: (model at: #numberValid).
    intTint := self tintFor: (model at: #intervalText) valid: (model at: #intervalValid).
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 24;
            alignment: #stretch;
            add: (Label new
                text: 'The NumericValidationBehavior is a behavior that allows the user to determine if text input is a valid numeric value. For example, an Entry control can be styled differently depending on whether a valid or an invalid numeric input is provided. Additional properties handling validation are inherited from ValidationBehavior';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Text color will be changed according to the configured style in case of an invalid numeric format or when the numeric value is outside of the configured boundaries (min: 1.0, max: 100.0). Maximum decimal places value equals 2.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #numberText) asString);
                placeholder: 'Number';
                backgroundColor: '#FFFFFF';
                fontSize: 14;
                foregroundColor: numTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setNumberText.
                        #value -> val
                    }
                ];
                yourself);
            add: (Button new
                text: 'Set Entry Value To Null';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #setSafeEntryValue ];
                yourself);
            add: (Label new
                text: 'After entering text, the above button sets the Entry value to null and shows a Toast that says so. NumericValidationBehavior treats null as an invalid value instead of throwing an exception.';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'The Interval property restricts input to multiples of a given value. Below, only multiples of 5 within the range (min: 0.0, max: 100.0) are considered valid - e.g. 0, 5, 10 ... 100.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #intervalText) asString);
                placeholder: 'Multiple of 5';
                backgroundColor: '#FFFFFF';
                fontSize: 14;
                foregroundColor: intTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIntervalText.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI ProgressBarAnimationBehaviorPage.xaml + ProgressBarAnimationBehaviorViewModel"
SmalltalkMVUApp subclass: #ProgressBarAnimationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ProgressBarAnimationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #progress -> 0.0.
        #progressFrom -> 0.0.
        #progressTarget -> 0.0.
        #progressStep -> 0.
        #status -> ''
    }
]



ProgressBarAnimationBehaviorPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    "AppShell forwards timed msgs through #sampleMsg."
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



ProgressBarAnimationBehaviorPageApp >> beginProgress: target model: model status: statusText [
    <protocol: 'mvu-lifecycle'>
    | next |
    next := model at: #progressFrom putImmutable: (model at: #progress).
    next := next at: #progressTarget putImmutable: target.
    next := next at: #progressStep putImmutable: 0.
    next := next at: #status putImmutable: statusText.
    ^ next withCmd: (self sampleDelay: 16 key: #progressAnim msg: #tickProgress)
]



ProgressBarAnimationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType step from target shown next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #setTo0 -> [ self beginProgress: 0.0 model: model status: 'Progress set to 0' ].
        #setTo50 -> [ self beginProgress: 0.5 model: model status: 'Progress set to 50' ].
        #setTo100 -> [ self beginProgress: 1.0 model: model status: 'Progress set to 100' ].
        #tickProgress -> [
            step := (model at: #progressStep) + 1.
            from := model at: #progressFrom.
            target := model at: #progressTarget.
            shown := (step >= 16) ifTrue: [ target ] ifFalse: [ from + ((target - from) * (step / 16.0)) ].
            next := model at: #progress putImmutable: shown.
            next := next at: #progressStep putImmutable: step.
            (step >= 16) ifTrue: [ next ] ifFalse: [
                next withCmd: (self sampleDelay: 16 key: #progressAnim msg: #tickProgress)
            ]
        ].
        #behavior_ProgressBarAnimationBehavior -> [ model at: #status putImmutable: 'ProgressBarAnimationBehavior validated' ].
        #_ -> [ model ]
    }
]



ProgressBarAnimationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 50;
            add: (Label new
                text: 'The ProgressBarAnimationBehavior is a behavior that behavior that animates a ProgressBar';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (ProgressBar new
                progress: (model at: #progress);
                height: 12;
                foregroundColor: '#90CAF9';
                yourself);
            add: (Button new
                text: 'Set to 0';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #setTo0 ];
                yourself);
            add: (Button new
                text: 'Set to 50';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #setTo50 ];
                yourself);
            add: (Button new
                text: 'Set to 100';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #setTo100 ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI RequiredStringValidationBehaviorPage.xaml + RequiredStringValidationBehaviorViewModel"
SmalltalkMVUApp subclass: #RequiredStringValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

RequiredStringValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI RequiredStringValidationBehaviorPage — exact '123' + substring '123'."
    ^ #{
        #exactText -> ''.
        #substringText -> ''.
        #exactValid -> false.
        #substringValid -> false.
        #status -> ''
    }
]



RequiredStringValidationBehaviorPageApp >> tintFor: text valid: validFlag [
    <protocol: 'ui-views'>
    (((text asString) size) = 0) ifTrue: [ ^ '#1C1C1E' ].
    ^ ((validFlag == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ])
]



RequiredStringValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next text ok |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setExactText -> [
            text := (msg at: #value) asString.
            (text = ((model at: #exactText) asString)) ifTrue: [ ^ model ].
            ok := text = '123'.
            next := model at: #exactText putImmutable: text.
            next := next at: #exactValid putImmutable: ok.
            next at: #status putImmutable: (ok ifTrue: [ 'Exact match' ] ifFalse: [ 'Exact mismatch' ])
        ].
        #setSubstringText -> [
            text := (msg at: #value) asString.
            (text = ((model at: #substringText) asString)) ifTrue: [ ^ model ].
            ok := text includesSubstring: '123'.
            next := model at: #substringText putImmutable: text.
            next := next at: #substringValid putImmutable: ok.
            next at: #status putImmutable: (ok ifTrue: [ 'Substring OK' ] ifFalse: [ 'Substring missing 123' ])
        ].
        #behavior_RequiredStringValidationBehavior -> [
            text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
            ok := text = '123'.
            next := model at: #exactText putImmutable: text.
            next := next at: #exactValid putImmutable: ok.
            next at: #status putImmutable: (ok ifTrue: [ 'Exact match' ] ifFalse: [ 'Exact mismatch' ])
        ].
        #_ -> [ model ]
    }
]



RequiredStringValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | exactTint subTint |
    exactTint := self tintFor: (model at: #exactText) valid: (model at: #exactValid).
    subTint := self tintFor: (model at: #substringText) valid: (model at: #substringValid).
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 50;
            alignment: #stretch;
            add: (Label new
                text: 'The RequiredStringValidationBehavior is a behavior that allows the user to determine if text input is equal to specific text. For example, an Entry control can be styled differently depending on whether a valid or an invalid text input is provided. Additional properties handling validation are inherited from ValidationBehavior';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Text color will change accordingly to the style that is configured when a required string is not entered.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #exactText) asString);
                placeholder: 'Required String: 123. Exact match';
                backgroundColor: '#FFFFFF';
                fontSize: 14;
                foregroundColor: exactTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setExactText.
                        #value -> val
                    }
                ];
                yourself);
            add: (TextField new
                text: ((model at: #substringText) asString);
                placeholder: 'Required substring: 123';
                backgroundColor: '#FFFFFF';
                fontSize: 14;
                foregroundColor: subTint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setSubstringText.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI SelectAllTextBehaviorPage.xaml + SelectAllTextBehaviorViewModel"
SmalltalkMVUApp subclass: #SelectAllTextBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

SelectAllTextBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #status -> '' }
]



SelectAllTextBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ model
]



SelectAllTextBehaviorPageApp >> lorem [
    <protocol: 'ui-views'>
    ^ 'Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia deserunt mollit anim id est laborum.'
]



SelectAllTextBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | url |
    url := 'https://github.com/CommunityToolkit/Maui/'.
    ^ ScrollView new
        add: (VerticalStack new
            padding: 10;
            spacing: 20;
            alignment: #stretch;
            add: (Label new
                text: 'The SelectAllTextBehavior is a behavior that selects all text in an Entry / Editor when it becomes focused. Useful applications for this behavior would be custom url address bars, a copy paste button etc.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'Entry without the Behavior';
                fontSize: 14;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'When focused no text will be selected';
                fontSize: 14;
                italic;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                backgroundColor: '#ecf0f9';
                padding: 8;
                add: (TextField new
                    text: url;
                    backgroundColor: '#FAFAFA';
                    fontSize: 14;
                    foregroundColor: '#000000';
                    yourself);
                yourself);
            add: (Label new
                text: 'Entry with the Behavior';
                fontSize: 14;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'When focused all text will be selected';
                fontSize: 14;
                italic;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                backgroundColor: '#ecf0f9';
                padding: 8;
                add: (TextField new
                    text: url;
                    backgroundColor: '#FAFAFA';
                    fontSize: 14;
                    foregroundColor: '#000000';
                    selectAllOnFocus: true;
                    yourself);
                yourself);
            add: (Label new
                text: 'Editor without the Behavior';
                fontSize: 14;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'When focused no text will be selected';
                fontSize: 14;
                italic;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                backgroundColor: '#ecf0f9';
                padding: 8;
                add: (TextField new
                    text: (self lorem);
                    multiline: true;
                    backgroundColor: '#FAFAFA';
                    fontSize: 14;
                    foregroundColor: '#000000';
                    yourself);
                yourself);
            add: (Label new
                text: 'Editor with the Behavior';
                fontSize: 14;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'When focused all text will be selected';
                fontSize: 14;
                italic;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                backgroundColor: '#ecf0f9';
                padding: 8;
                add: (TextField new
                    text: (self lorem);
                    multiline: true;
                    selectAllOnFocus: true;
                    backgroundColor: '#FAFAFA';
                    fontSize: 14;
                    foregroundColor: '#000000';
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI SetFocusOnEntryCompletedBehaviorPage.xaml + SetFocusOnEntryCompletedBehaviorViewModel"
SmalltalkMVUApp subclass: #SetFocusOnEntryCompletedBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

SetFocusOnEntryCompletedBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI SetFocusOnEntryCompleted — Entry1→2→3→4 via Completed / Return."
    ^ #{ #status -> '' }
]



SetFocusOnEntryCompletedBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ model
]



SetFocusOnEntryCompletedBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 12;
            alignment: #stretch;
            add: (Label new
                text: 'The SetFocusOnEntryCompletedBehavior is an attached property for entries that allows the user to specify which VisualElement should gain focus after the user completes that entry.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                focusKey: #entry1;
                nextFocusKey: #entry2;
                backgroundColor: '#FAFAFA';
                placeholder: 'Entry 1 (Tap `Next` or `Enter` or `Return` when finished)';
                foregroundColor: '#000000';
                yourself);
            add: (TextField new
                focusKey: #entry2;
                nextFocusKey: #entry3;
                backgroundColor: '#FAFAFA';
                placeholder: 'Entry 2 (Tap `Next` or `Enter` or `Return` on the keyboard when finished)';
                foregroundColor: '#000000';
                yourself);
            add: (TextField new
                focusKey: #entry3;
                nextFocusKey: #entry4;
                backgroundColor: '#FAFAFA';
                placeholder: 'Entry 3 (Tap `Next` or `Enter` or `Return` on the keyboard when finished)';
                foregroundColor: '#000000';
                yourself);
            add: (TextField new
                focusKey: #entry4;
                backgroundColor: '#FAFAFA';
                placeholder: 'Entry 4 (no next entry this time)';
                foregroundColor: '#000000';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI OverflowingTitleViewPage.xaml + OverflowingTitleViewPageViewModel"
SmalltalkMVUApp subclass: #OverflowingTitleViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

OverflowingTitleViewPageApp >> init [
    ^ #{ #status -> '' }
]



OverflowingTitleViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #backButtonClicked -> [ model at: #status putImmutable: 'back' ].
        #_ -> [ model ]
    }
]



OverflowingTitleViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 8;
        add: (VerticalStack new
            spacing: 8;
            add: (Label new
                text: 'TITLE VIEW';
                alignment: #center;
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            yourself);
        add: (VerticalStack new
            spacing: 8;
            add: (Label new
                text: 'Top line';
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            add: (VerticalStack new
                padding: 30;
                spacing: 25;
                add: (Image new
                    source: 'dotnet_bot.png';
                    height: 185;
                    aspectFit;
                    yourself);
                add: (Label new
                    text: 'Hello, World!';
                    fontSize: 14;
                    color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                    yourself);
                add: (Label new
                    text: 'Welcome to 
.NET Multi-platform App UI';
                    fontSize: 14;
                    color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                    yourself);
                add: (Button new
                    text: 'Back';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    alignment: #stretch;
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #backButtonClicked ];
                    yourself);
                yourself);
            add: (Label new
                text: 'Bottom';
                alignment: #end;
                fontSize: 14;
                color: '{AppThemeBinding Light={StaticResource Gray900}, Dark={StaticResource White}}';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI StatusBarBehaviorPage.xaml + StatusBarBehaviorViewModel"
"Desktop/Live: OS status bar is unchanged (same as Mac Catalyst / Windows). Preview strip + MVU mirror the sample UI."
SmalltalkMVUApp subclass: #StatusBarBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

StatusBarBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #redSliderValue -> 0.5.
        #greenSliderValue -> 0.5.
        #blueSliderValue -> 0.5.
        #alphaSliderValue -> 1.0.
        #isLightContentChecked -> false.
        #isDarkContentChecked -> false.
        #isDefaultChecked -> true.
        #isModalOpen -> false.
        #status -> ''
    }
]



StatusBarBehaviorPageApp >> statusBarColorHex: model [
    <protocol: 'ui-views'>
    ^ '' rgbaHexR: (model at: #redSliderValue) g: (model at: #greenSliderValue) b: (model at: #blueSliderValue) a: (model at: #alphaSliderValue)
]



StatusBarBehaviorPageApp >> statusBarStyleName: model [
    <protocol: 'ui-views'>
    (model at: #isLightContentChecked) ifTrue: [ ^ 'LightContent' ].
    (model at: #isDarkContentChecked) ifTrue: [ ^ 'DarkContent' ].
    ^ 'Default'
]



StatusBarBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setRedSliderValue -> [ model at: #redSliderValue putImmutable: (msg at: #value) ].
        #setGreenSliderValue -> [ model at: #greenSliderValue putImmutable: (msg at: #value) ].
        #setBlueSliderValue -> [ model at: #blueSliderValue putImmutable: (msg at: #value) ].
        #setAlphaSliderValue -> [ model at: #alphaSliderValue putImmutable: (msg at: #value) ].
        #selectDefaultStyle -> [
            | next |
            next := model at: #isDefaultChecked putImmutable: true.
            next := next at: #isLightContentChecked putImmutable: false.
            next at: #isDarkContentChecked putImmutable: false
        ].
        #selectLightStyle -> [
            | next |
            next := model at: #isDefaultChecked putImmutable: false.
            next := next at: #isLightContentChecked putImmutable: true.
            next at: #isDarkContentChecked putImmutable: false
        ].
        #selectDarkStyle -> [
            | next |
            next := model at: #isDefaultChecked putImmutable: false.
            next := next at: #isLightContentChecked putImmutable: false.
            next at: #isDarkContentChecked putImmutable: true
        ].
        #openModalStatusBar -> [ model at: #isModalOpen putImmutable: true ].
        #closeModalStatusBar -> [ model at: #isModalOpen putImmutable: false ].
        #titleViewShellButtonClicked -> [
            model at: #status putImmutable: 'Shell.TitleView (sample navigation stub on Live)'
        ].
        #_ -> [ model ]
    }
]



StatusBarBehaviorPageApp >> colorControls: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        add: (Label new
            text: 'Slide to change StatusBar color';
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Label new
            text: 'Red';
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Slider new
            value: (model at: #redSliderValue);
            min: 0;
            max: 1;
            foregroundColor: '#FF0000';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setRedSliderValue.
                    #value -> val
                }
            ];
            yourself);
        add: (Label new
            text: 'Green';
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Slider new
            value: (model at: #greenSliderValue);
            min: 0;
            max: 1;
            foregroundColor: '#008000';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setGreenSliderValue.
                    #value -> val
                }
            ];
            yourself);
        add: (Label new
            text: 'Blue';
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Slider new
            value: (model at: #blueSliderValue);
            min: 0;
            max: 1;
            foregroundColor: '#0000FF';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setBlueSliderValue.
                    #value -> val
                }
            ];
            yourself);
        add: (HorizontalStack new
            spacing: 4;
            add: (Label new
                text: 'Alpha:';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ((model at: #alphaSliderValue) asString);
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            yourself);
        add: (Stepper new
            value: (model at: #alphaSliderValue);
            min: 0;
            max: 1;
            increment: 0.1;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setAlphaSliderValue.
                    #value -> val
                }
            ];
            yourself);
        yourself
]



StatusBarBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body hex style |
    hex := self statusBarColorHex: model.
    style := self statusBarStyleName: model.
    body := ScrollView new
        add: (VerticalStack new
            padding: 15;
            spacing: 24;
            add: (Label new
                text: 'NOTE: StatusBarBehavior changes the status bar on Android and iOS only. It has no effect on Mac Catalyst and Windows.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ((('Preview (desktop stand-in): ' , style) , '  ') , hex);
                fontSize: 13;
                color: '#3C3C43';
                yourself);
            add: (Card new
                height: 28;
                cornerRadius: 6;
                backgroundColor: hex;
                yourself);
            add: (self colorControls: model dispatch: dispatch);
            add: (Label new
                text: 'Select StatusBar style';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                spacing: 15;
                add: (Switch new
                    text: 'Default';
                    isOn: (model at: #isDefaultChecked);
                    onChange: [ :on |
                        on ifTrue: [ dispatch value: #selectDefaultStyle ]
                    ];
                    yourself);
                add: (Switch new
                    text: 'Light Content';
                    isOn: (model at: #isLightContentChecked);
                    onChange: [ :on |
                        on ifTrue: [ dispatch value: #selectLightStyle ]
                    ];
                    yourself);
                add: (Switch new
                    text: 'Dark Content';
                    isOn: (model at: #isDarkContentChecked);
                    onChange: [ :on |
                        on ifTrue: [ dispatch value: #selectDarkStyle ]
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Try StatusBarBehavior on Modal Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #center;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #openModalStatusBar ];
                yourself);
            add: (Button new
                text: 'Go to Shell.TitleView';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #center;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #titleViewShellButtonClicked ];
                yourself);
            yourself);
        yourself.
    (model at: #isModalOpen) ifFalse: [ ^ body ].
    ^ Overlay new
        add: body;
        add: (ModalLayer new
            backgroundColor: '#66000000';
            add: (Card new
                padding: 20;
                cornerRadius: 12;
                backgroundColor: '#FFFFFF';
                add: (VerticalStack new
                    spacing: 16;
                    add: (Label new
                        text: 'Modal StatusBar sample';
                        fontSize: 18;
                        bold;
                        color: '#1C1C1E';
                        yourself);
                    add: (Label new
                        text: 'Same controls; Pop dismisses (MAUI PushModalAsync stand-in).';
                        fontSize: 13;
                        color: '#3C3C43';
                        yourself);
                    add: (Card new
                        height: 28;
                        cornerRadius: 6;
                        backgroundColor: hex;
                        yourself);
                    add: (self colorControls: model dispatch: dispatch);
                    add: (Button new
                        text: 'Pop Modal Page';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        foregroundColor: '#FFFFFF';
                        alignment: #center;
                        onTap: [ dispatch value: #closeModalStatusBar ];
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI TextValidationBehaviorPage.xaml + TextValidationBehaviorViewModel"
"MAUI: RegexPattern=^[0-9]*$ DecorationsFlags=Trim ValidStyle=Green InvalidStyle=Red Flags=ValidateOnValueChanged."
SmalltalkMVUApp subclass: #TextValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

TextValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #inputText -> ''.
        #isValid -> true.
        #status -> ''
    }
]



TextValidationBehaviorPageApp >> applyTextValidation: model [
    <protocol: 'mvu-lifecycle'>
    | text valid next |
    text := ((model at: #inputText) asString) trimmed.
    "Empty matches ^[0-9]*$ → valid (green)."
    valid := text matchesRegex: '^[0-9]*$'.
    next := model at: #isValid putImmutable: valid.
    ^ next at: #status putImmutable: (valid ifTrue: [ '' ] ifFalse: [ 'Invalid' ])
]



TextValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #behavior_TextValidationBehavior -> [
            (((msg at: #value) asString) = ((model at: #inputText) asString)) ifTrue: [ ^ model ].
            next := model at: #inputText putImmutable: ((msg at: #value) asString).
            self applyTextValidation: next
        ].
        #_ -> [ model ]
    }
]



TextValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | tint |
    tint := ((model at: #isValid) == true) ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ].
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 50;
            alignment: #start;
            add: (Label new
                text: 'The TextValidationBehavior is a behavior that allows the user to validate a given text depending on specified parameters. By adding this behavior to an InputView inherited control (i.e. Entry) it can be styled differently depending on whether a valid or an invalid text value is provided. It offers various built-in checks such as checking for a certain length or whether or not the input value matches a specific regular expression. Additional properties handling validation are inherited from ValidationBehavior';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Text color will change accordingly to the style that is configured when a text validation is failed.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #inputText) asString);
                backgroundColor: '#FAFAFA';
                placeholder: 'Only numbers allowed';
                foregroundColor: tint;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #behavior_TextValidationBehavior.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI TouchBehaviorPage.xaml + TouchBehaviorViewModel"
SmalltalkMVUApp subclass: #TouchBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

TouchBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI Picker sheet + DisplayAlert stand-in (#isAlertOpen / #alertMessage)."
    ^ #{
        #touchCount -> 0.
        #longPressCount -> 0.
        #imageTouchCount -> 0.
        #selectedMonkey -> 'Baboon'.
        #pickerDraft -> 'Baboon'.
        #isPickerOpen -> false.
        #isAlertOpen -> false.
        #alertMessage -> ''.
        #monkeys -> #(
            'Baboon'
            'Capuchin Monkey'
            'Blue Monkey'
            'Squirrel Monkey'
            'Golden Lion Tamarin'
            'Howler Monkey'
            'Japanese Macaque'
        ).
        #status -> ''
    }
]



TouchBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next draft |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #parentClicked -> [ model at: #status putImmutable: 'Parent Clicked' ].
        #childClicked -> [ model at: #status putImmutable: 'Child Clicked' ].
        #openMonkeyPicker -> [
            next := model at: #pickerDraft putImmutable: (model at: #selectedMonkey).
            next at: #isPickerOpen putImmutable: true
        ].
        #selectPickerDraft -> [
            draft := (msg at: #value) asString.
            (draft = ((model at: #pickerDraft) asString)) ifTrue: [ ^ model ].
            model at: #pickerDraft putImmutable: draft
        ].
        #confirmMonkeyPicker -> [
            next := model at: #selectedMonkey putImmutable: (model at: #pickerDraft).
            next at: #isPickerOpen putImmutable: false
        ].
        #closeMonkeyPicker -> [ model at: #isPickerOpen putImmutable: false ].
        #selectMonkey -> [
            | monkey |
            monkey := (msg at: #value) asString.
            model at: #selectedMonkey putImmutable: monkey
        ].
        #monkeySelected -> [
            | monkey text |
            monkey := (msg at: #value) asString.
            monkey := (monkey == nil) ifTrue: [ '' ] ifFalse: [ monkey ].
            text := (monkey == '') ifTrue: [ 'No monkey selected' ] ifFalse: [ 'Selected monkey: ' , monkey ].
            next := model at: #alertMessage putImmutable: text.
            next := next at: #status putImmutable: text.
            next at: #isAlertOpen putImmutable: true
        ].
        #dismissMonkeyAlert -> [ model at: #isAlertOpen putImmutable: false ].
        #increaseTouchCount -> [ model at: #touchCount putImmutable: ((model at: #touchCount) + 1) ].
        #increaseLongPressCount -> [
            model at: #longPressCount putImmutable: ((model at: #longPressCount) + 1)
        ].
        #increaseImageTouchCount -> [
            | bump |
            bump := model.
            bump := bump at: #imageTouchCount putImmutable: ((bump at: #imageTouchCount) + 1).
            bump := bump at: #touchCount putImmutable: ((bump at: #touchCount) + 1).
            bump
        ].
        #behavior_ImageTouchBehavior -> [ model at: #touchCount putImmutable: ((model at: #touchCount) + 1) ].
        #behavior_TouchBehavior -> [ model at: #touchCount putImmutable: ((model at: #touchCount) + 1) ].
        #_ -> [ model ]
    }
]



TouchBehaviorPageApp >> monkeyPickerSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Centered picker card (hosted inside ModalLayer) — MAUI Picker popup."
    ^ Card new
        width: 300;
        backgroundColor: '#FFFFFF';
        cornerRadius: 14;
        padding: 8;
        add: (VerticalStack new
            spacing: 8;
            alignment: #stretch;
            add: (ScrollView new
                height: 280;
                add: (ListView new
                    items: (model at: #monkeys);
                    selectedItem: (model at: #pickerDraft);
                    spacing: 0;
                    onSelect: [ :item |
                        dispatch value: #{
                            #type -> #selectPickerDraft.
                            #value -> (item asString)
                        }
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Done';
                padding: 14;
                cornerRadius: 10;
                backgroundColor: '#E5E5EA';
                foregroundColor: '#1C1C1E';
                alignment: #stretch;
                onTap: [ dispatch value: #confirmMonkeyPicker ];
                yourself);
            yourself);
        yourself
]



TouchBehaviorPageApp >> monkeyAlertSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI DisplayAlert stand-in: message + Ok."
    ^ Card new
        width: 280;
        backgroundColor: '#FFFFFF';
        cornerRadius: 14;
        padding: 20;
        add: (VerticalStack new
            spacing: 20;
            alignment: #stretch;
            add: (Label new
                text: ((model at: #alertMessage) asString);
                fontSize: 16;
                color: '#1C1C1E';
                alignment: #center;
                yourself);
            add: (Button new
                text: 'Ok';
                padding: 12;
                cornerRadius: 10;
                backgroundColor: '#FFFFFF';
                foregroundColor: '#007AFF';
                alignment: #stretch;
                onTap: [ dispatch value: #dismissMonkeyAlert ];
                yourself);
            yourself);
        yourself
]



TouchBehaviorPageApp >> formBody: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 20;
            alignment: #center;
            padding: 16;
            add: (Label new
                text: ('Touches: ' , ((model at: #touchCount) asString));
                alignment: #center;
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: (model at: #status);
                alignment: #center;
                fontSize: 12;
                color: '#8E8E93';
                yourself);
            add: (Label new
                text: 'Image | Pressed Image';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Image new
                source: 'button.png';
                pressedSource: 'button_pressed.png';
                width: 100;
                height: 100;
                onTap: [ dispatch value: #increaseTouchCount ];
                yourself);
            add: (Label new
                text: 'Scale | Fade | Animated';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                alignment: #center;
                spacing: 8;
                animateOnTap: (Anim scaleFadePulseTo: 0.8 opacity: 0.6 ms: 250);
                onTap: [ dispatch value: #increaseTouchCount ];
                add: (Card new
                    width: 10;
                    height: 100;
                    padding: 0;
                    backgroundColor: '#FFD700';
                    yourself);
                add: (Label new
                    text: 'The entire layout receives touches';
                    alignment: #center;
                    fontSize: 14;
                    color: '#1C1C1E';
                    yourself);
                add: (Card new
                    width: 10;
                    height: 100;
                    padding: 0;
                    backgroundColor: '#FFD700';
                    yourself);
                yourself);
            add: (Label new
                text: 'Long Press | Hover';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ('Long press count: ' , ((model at: #longPressCount) asString));
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                padding: 20;
                backgroundColor: '#000000';
                hoveredBackgroundColor: '#6E6E73';
                hoveredScale: 1.2;
                alignment: #center;
                onTap: [ dispatch value: #increaseTouchCount ];
                onLongPress: [ dispatch value: #increaseLongPressCount ];
                add: (Label new
                    text: 'TITLE';
                    fontSize: 24;
                    color: #white;
                    yourself);
                yourself);
            add: (Label new
                text: 'Color | Rotation | Animated';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                padding: 20;
                backgroundColor: '#FFD700';
                pressedBackgroundColor: '#FFA500';
                pressedRotation: 15;
                pressAnimationMs: 500;
                alignment: #center;
                onTap: [ dispatch value: #increaseTouchCount ];
                add: (Label new
                    text: 'TITLE';
                    fontSize: 24;
                    color: #white;
                    yourself);
                yourself);
            add: (Label new
                text: 'Image | Translation | Spring';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ('Image touches: ' , ((model at: #imageTouchCount) asString));
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Image new
                source: 'button.png';
                width: 100;
                height: 100;
                animateOnTap: (Anim scalePulseTo: 0.92 ms: 100);
                onTap: [ dispatch value: #increaseImageTouchCount ];
                yourself);
            add: (Label new
                text: 'Nested TouchBehaviors';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                width: 200;
                height: 200;
                padding: 50;
                backgroundColor: '#FFFF00';
                alignment: #center;
                onTap: [ dispatch value: #parentClicked ];
                add: (Card new
                    width: 100;
                    height: 100;
                    padding: 0;
                    backgroundColor: '#FF0000';
                    onTap: [ dispatch value: #childClicked ];
                    yourself);
                yourself);
            add: (Label new
                text: 'Command with parameter example';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 12;
                cornerRadius: 8;
                backgroundColor: '#FFFFFF';
                onTap: [ dispatch value: #openMonkeyPicker ];
                add: (Label new
                    text: ((model at: #selectedMonkey) asString);
                    fontSize: 14;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (Card new
                padding: 20;
                height: 200;
                backgroundColor: '#FFA500';
                cornerRadius: 20;
                alignment: #stretch;
                onTap: [
                    dispatch value: #{
                        #type -> #monkeySelected.
                        #value -> (model at: #selectedMonkey)
                    }
                ];
                add: (Label new
                    text: 'Press me to announce the selected monkey!';
                    alignment: #center;
                    fontSize: 18;
                    bold;
                    color: #white;
                    yourself);
                yourself);
            add: (Label new
                text: 'Input transparency for nested layouts';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 20;
                backgroundColor: '#00000000';
                animateOnTap: (Anim scalePulseTo: 0.9 ms: 150);
                onTap: [ dispatch value: #increaseTouchCount ];
                add: (HorizontalStack new
                    spacing: 10;
                    add: (Card new
                        width: 40;
                        height: 40;
                        padding: 0;
                        cornerRadius: 20;
                        backgroundColor: '#A4CF5B';
                        yourself);
                    add: (VerticalStack new
                        spacing: 0;
                        alignment: #center;
                        add: (Label new
                            text: 'Lorem Ipsum';
                            fontSize: 20;
                            color: '#1C1C1E';
                            yourself);
                        add: (Label new
                            text: 'Lorem ipsum dolor sit amet, consectetur adipiscing elit. Nam gravida, sapien in volutpat ornare, magna dui condimentum dui, quis egestas tellus leo non nulla. Quisque sit amet neque dapibus, congue justo non, dapibus dolor.';
                            fontSize: 12;
                            color: '#1C1C1E';
                            yourself);
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



TouchBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | page sheet |
    page := self formBody: model dispatch: dispatch.
    ((model at: #isAlertOpen) == true) ifTrue: [
        ^ Overlay new
            add: page;
            add: (ModalLayer new
                backgroundColor: '#66000000';
                add: (self monkeyAlertSheet: model dispatch: dispatch);
                yourself);
            yourself
    ].
    ((model at: #isPickerOpen) == true) ifFalse: [ ^ page ].
    "Real modal: page stays visible under a gray scrim; Done confirms the draft."
    sheet := self monkeyPickerSheet: model dispatch: dispatch.
    ^ Overlay new
        add: page;
        add: (ModalLayer new
            backgroundColor: '#66000000';
            add: sheet;
            yourself);
        yourself
]



"Migrated from MAUI TouchBehaviorCollectionViewMultipleSelectionPage + ViewModel"
SmalltalkMVUApp subclass: #TouchBehaviorCollectionViewMultipleSelectionPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

TouchBehaviorCollectionViewMultipleSelectionPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #contentCreators -> #(
            'Brandon Minnick'
            'Gerald Versluis'
            'Jay Cho'
            'Kym Phillpotts'
            'Pedro Jesus'
            'Shaun Lawrence'
            'Vladislav Antonyuk'
            'Víctor Hugo García Hernández'
            'James Crutchley'
            'Clifford Agius'
        ).
        #creatorResources -> #(
            'https://codetraveler.io/'
            'https://blog.verslu.is/'
            'https://github.com/JoonghyunCho'
            'https://kymphillpotts.com'
            'https://github.com/pictos'
            'https://github.com/bijington'
            'https://vladislavantonyuk.github.io'
            ''
            ''
            'https://cliffordagius.co.uk/'
        ).
        #creatorImages -> #(
            'https://avatars.githubusercontent.com/u/13558917'
            'https://avatars.githubusercontent.com/u/939291'
            'https://avatars.githubusercontent.com/u/14328614'
            'https://avatars.githubusercontent.com/u/1327346'
            'https://avatars.githubusercontent.com/u/20712372'
            'https://avatars.githubusercontent.com/u/17139988'
            'https://avatars.githubusercontent.com/u/33021114'
            'https://avatars.githubusercontent.com/u/1047398'
            'https://avatars.githubusercontent.com/u/4167863'
            'https://avatars.githubusercontent.com/u/5613809'
        ).
        #selectedItems -> #( ).
        #lastTappedName -> ''.
        #toastShown -> false.
        #toastText -> ''.
        #status -> ''
    }
]



TouchBehaviorCollectionViewMultipleSelectionPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



TouchBehaviorCollectionViewMultipleSelectionPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next name selected kept newSelected |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #onRowTapped -> [
            name := (msg at: #value) asString.
            selected := model at: #selectedItems.
            kept := selected select: [ :n |
                ((n asString) = name) not
            ].
            newSelected := (kept size = (selected size)) ifTrue: [ selected addImmutable: name ] ifFalse: [ kept ].
            next := model at: #selectedItems putImmutable: newSelected.
            next := next at: #lastTappedName putImmutable: name.
            next := next at: #status putImmutable: (name , ' Tapped').
            next := next at: #toastShown putImmutable: true.
            next := next at: #toastText putImmutable: ('Number of Creators Selected: ' , (newSelected size asString)).
            next withCmd: (self sampleDelay: 2000 key: #toastAuto msg: #toastTimedOut)
        ].
        #toastTimedOut -> [
            next := model at: #toastShown putImmutable: false.
            next at: #toastText putImmutable: ''
        ].
        #_ -> [ model ]
    }
]



TouchBehaviorCollectionViewMultipleSelectionPageApp >> isSelected: name in: model [
    <protocol: 'ui-views'>
    | matches |
    matches := (model at: #selectedItems) select: [ :n |
        (n asString) = (name asString)
    ].
    ^ (matches size) > 0
]



TouchBehaviorCollectionViewMultipleSelectionPageApp >> creatorRowAt: index model: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | name resource image selected |
    name := (model at: #contentCreators) at: index.
    resource := (model at: #creatorResources) at: index.
    image := (model at: #creatorImages) at: index.
    selected := self isSelected: name in: model.
    "Match MAUI CreatorsDataTemplate: Resource label + 100x100 image, no gaps."
    ^ VerticalStack new
        spacing: 0;
        padding: 0;
        alignment: #center;
        backgroundColor: (selected ifTrue: [ '#D0D0D0' ] ifFalse: [ '#FFFFFF' ]);
        animateOnTap: (Anim scaleFadePulseTo: 0.96 opacity: 0.85 ms: 120);
        onTap: [
            dispatch value: #{
                #type -> #onRowTapped.
                #value -> name
            }
        ];
        add: (Label new
            text: (resource asString);
            alignment: #center;
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Image new
            source: (image asString);
            width: 100;
            height: 100;
            yourself);
        yourself
]



TouchBehaviorCollectionViewMultipleSelectionPageApp >> toastChrome: model [
    <protocol: 'ui-views'>
    ((model at: #toastShown) == true) ifFalse: [ ^ nil ].
    ^ Card new
        padding: 14;
        cornerRadius: 24;
        backgroundColor: '#323232';
        add: (Label new
            text: ((model at: #toastText) asString);
            fontSize: 14;
            alignment: #center;
            color: '#FFFFFF';
            yourself);
        yourself
]



TouchBehaviorCollectionViewMultipleSelectionPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | page toast |
    page := DockPanel new
        backgroundColor: '#FFFFFF';
        add: (Label new
            dock: #top;
            text: 'This page demonstrates how to use the TouchBehavior inside of a CollectionView when SelectionMode.Multiple is in use';
            alignment: #center;
            padding: 12;
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (ScrollView new
            add: (VerticalStack new
                spacing: 0;
                padding: 0;
                backgroundColor: '#FFFFFF';
                alignment: #center;
                add: (self creatorRowAt: 1 model: model dispatch: dispatch);
                add: (self creatorRowAt: 2 model: model dispatch: dispatch);
                add: (self creatorRowAt: 3 model: model dispatch: dispatch);
                add: (self creatorRowAt: 4 model: model dispatch: dispatch);
                add: (self creatorRowAt: 5 model: model dispatch: dispatch);
                add: (self creatorRowAt: 6 model: model dispatch: dispatch);
                add: (self creatorRowAt: 7 model: model dispatch: dispatch);
                add: (self creatorRowAt: 8 model: model dispatch: dispatch);
                add: (self creatorRowAt: 9 model: model dispatch: dispatch);
                add: (self creatorRowAt: 10 model: model dispatch: dispatch);
                yourself);
            yourself);
        yourself.
    toast := self toastChrome: model.
    (toast == nil) ifTrue: [ ^ page ].
    ^ Overlay new
        add: page;
        add: (VerticalStack new
            alignment: #end;
            padding: 16;
            add: toast;
            yourself);
        yourself
]



"Migrated from MAUI UriValidationBehaviorPage.xaml + UriValidationBehaviorViewModel"
SmalltalkMVUApp subclass: #UriValidationBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

UriValidationBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI UriValidationBehavior Flags=ValidateOnValueChanged; ValidStyle=Green InvalidStyle=Red."
    ^ #{
        #absoluteText -> ''.
        #absoluteValid -> false.
        #relativeText -> ''.
        #relativeValid -> false.
        #relativeOrAbsoluteText -> ''.
        #relativeOrAbsoluteValid -> false.
        #status -> ''
    }
]



UriValidationBehaviorPageApp >> tintFor: valid [
    <protocol: 'ui-views'>
    ^ (valid == true) ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ]
]



UriValidationBehaviorPageApp >> textKeyForKind: kind [
    <protocol: 'mvu-lifecycle'>
    ^ kind asString match: #{
        'Absolute' -> [ #absoluteText ].
        'Relative' -> [ #relativeText ].
        'RelativeOrAbsolute' -> [ #relativeOrAbsoluteText ].
        #_ -> [ #absoluteText ]
    }
]



UriValidationBehaviorPageApp >> validKeyForKind: kind [
    <protocol: 'mvu-lifecycle'>
    ^ kind asString match: #{
        'Absolute' -> [ #absoluteValid ].
        'Relative' -> [ #relativeValid ].
        'RelativeOrAbsolute' -> [ #relativeOrAbsoluteValid ].
        #_ -> [ #absoluteValid ]
    }
]



UriValidationBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next text kind textKey validKey valid |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #behavior_UriValidationBehavior -> [
            text := (msg at: #value) asString.
            kind := (msg at: #kind).
            kind := ((kind == nil) ifTrue: [ 'Absolute' ] ifFalse: [ kind asString ]).
            (kind size = 0) ifTrue: [ kind := 'Absolute' ].
            textKey := self textKeyForKind: kind.
            validKey := self validKeyForKind: kind.
            (((text asString) = ((model at: textKey) asString)) ifTrue: [ ^ model ]).
            next := model at: textKey putImmutable: text.
            valid := (text asString trimmed) isValidUriKind: kind.
            next := next at: validKey putImmutable: valid.
            next at: #status putImmutable: (valid ifTrue: [ 'Valid URI' ] ifFalse: [ 'Invalid URI' ])
        ].
        #_ -> [ model ]
    }
]



UriValidationBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 50;
            alignment: #start;
            add: (Label new
                text: 'The UriValidationBehavior is a behavior that allows users to determine whether or not text input is a valid URI. For example, an Entry control can be styled differently depending on whether a valid or an invalid URI is provided. Additional properties handling validation are inherited from ValidationBehavior';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Text color will change accordingly to the style that is configured when a invalid URI is entered.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #absoluteText) asString);
                backgroundColor: #transparent;
                alignment: #stretch;
                placeholder: 'UriKind: Absolute';
                fontSize: 14;
                foregroundColor: (self tintFor: (model at: #absoluteValid));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #behavior_UriValidationBehavior.
                        #kind -> 'Absolute'.
                        #value -> val
                    }
                ];
                yourself);
            add: (TextField new
                text: ((model at: #relativeText) asString);
                backgroundColor: #transparent;
                alignment: #stretch;
                placeholder: 'UriKind: Relative';
                fontSize: 14;
                foregroundColor: (self tintFor: (model at: #relativeValid));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #behavior_UriValidationBehavior.
                        #kind -> 'Relative'.
                        #value -> val
                    }
                ];
                yourself);
            add: (TextField new
                text: ((model at: #relativeOrAbsoluteText) asString);
                backgroundColor: #transparent;
                alignment: #stretch;
                placeholder: 'UriKind: RelativeOrAbsolute';
                fontSize: 14;
                foregroundColor: (self tintFor: (model at: #relativeOrAbsoluteValid));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #behavior_UriValidationBehavior.
                        #kind -> 'RelativeOrAbsolute'.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI UserStoppedTypingBehaviorPage.xaml + UserStoppedTypingBehaviorViewModel"
SmalltalkMVUApp subclass: #UserStoppedTypingBehaviorPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

UserStoppedTypingBehaviorPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI defaults: StoppedTypingTimeThreshold=1000, MinimumLengthThreshold=0."
    ^ #{
        #timeThresholdMs -> '1000'.
        #minimumLength -> '0'.
        #dismissKeyboard -> false.
        #searchQuery -> ''.
        #performedSearches -> ''.
        #status -> ''
    }
]



UserStoppedTypingBehaviorPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    "AppShell forwards timed msgs through #sampleMsg."
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



UserStoppedTypingBehaviorPageApp >> parseNonNegative: text fallback: fallback [
    <protocol: 'mvu-lifecycle'>
    | n |
    n := (text asString) asInteger.
    (n < 0) ifTrue: [ ^ fallback ].
    ^ n
]



UserStoppedTypingBehaviorPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next text ms minLen line terms |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #setTimeThreshold -> [
            next := model at: #timeThresholdMs putImmutable: ((msg at: #value) asString).
            next at: #status putImmutable: ''
        ].
        #setMinimumLength -> [
            next := model at: #minimumLength putImmutable: ((msg at: #value) asString).
            next at: #status putImmutable: ''
        ].
        #setDismissKeyboard -> [
            next := model at: #dismissKeyboard putImmutable: ((msg at: #value) == true).
            next at: #status putImmutable: ''
        ].
        #behavior_UserStoppedTypingBehavior -> [
            "Debounce: cancel prior timer; fire #search after StoppedTypingTimeThreshold when length OK."
            text := (msg at: #value) asString.
            next := model at: #searchQuery putImmutable: text.
            minLen := self parseNonNegative: (model at: #minimumLength) fallback: 0.
            (text size < minLen) ifTrue: [ ^ next withCmd: (Cmd cancel: #stoppedTyping) ].
            ms := self parseNonNegative: (model at: #timeThresholdMs) fallback: 1000.
            next withCmd: (Cmd batch: #(
                (Cmd cancel: #stoppedTyping)
                (self sampleDelay: ms key: #stoppedTyping msg: #{
                    #type -> #search.
                    #value -> text
                })
            ))
        ].
        #search -> [
            terms := (msg at: #value).
            terms := ((terms == nil) ifTrue: [ (model at: #searchQuery) asString ] ifFalse: [ terms asString ]).
            minLen := self parseNonNegative: (model at: #minimumLength) fallback: 0.
            (terms size < minLen) ifTrue: [ ^ model ].
            line := 'Performed search for: ' , terms.
            next := model at: #performedSearches putImmutable: ((line , '
') , ((model at: #performedSearches) asString)).
            next at: #status putImmutable: line
        ].
        #_ -> [ model ]
    }
]



UserStoppedTypingBehaviorPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 20;
            padding: 20;
            backgroundColor: '#FFFFFF';
            add: (Label new
                text: 'The UserStoppedTypingBehavior is a behavior that allows the user to trigger an action when a user has stopped data input any InputView derivate like Entry or SearchBar. Examples of its usage include triggering a search when a user has stopped entering their search query.';
                fontSize: 14;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'This behavior waits for the user to stop typing and then executes a Command. The waiting threshold is adjustable, as well as there is an option to dismiss the keyboard after the user has stopped typing.';
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 16;
                cornerRadius: 10;
                backgroundColor: '#FFFFFF';
                borderColor: '#C6C6C8';
                add: (VerticalStack new
                    spacing: 8;
                    add: (DockPanel new
                        add: (TextField new
                            dock: #right;
                            width: 120;
                            text: ((model at: #timeThresholdMs) asString);
                            backgroundColor: '#FAFAFA';
                            alignment: #center;
                            foregroundColor: '#000000';
                            onChange: [ :val |
                                dispatch value: #{
                                    #type -> #setTimeThreshold.
                                    #value -> val
                                }
                            ];
                            yourself);
                        add: (Label new
                            text: 'User stopped typing time threshold (in ms)';
                            alignment: #start;
                            fontSize: 14;
                            color: '#1C1C1E';
                            yourself);
                        yourself);
                    add: (DockPanel new
                        add: (TextField new
                            dock: #right;
                            width: 120;
                            text: ((model at: #minimumLength) asString);
                            backgroundColor: '#FAFAFA';
                            alignment: #center;
                            foregroundColor: '#000000';
                            onChange: [ :val |
                                dispatch value: #{
                                    #type -> #setMinimumLength.
                                    #value -> val
                                }
                            ];
                            yourself);
                        add: (Label new
                            text: 'Minimum length threshold (number of characters)';
                            alignment: #start;
                            fontSize: 14;
                            color: '#1C1C1E';
                            yourself);
                        yourself);
                    add: (DockPanel new
                        add: (Switch new
                            dock: #right;
                            isOn: (model at: #dismissKeyboard);
                            alignment: #end;
                            onChange: [ :val |
                                dispatch value: #{
                                    #type -> #setDismissKeyboard.
                                    #value -> val
                                }
                            ];
                            yourself);
                        add: (Label new
                            text: 'Should dismiss keyboard automatically';
                            alignment: #start;
                            fontSize: 14;
                            color: '#1C1C1E';
                            yourself);
                        yourself);
                    yourself);
                yourself);
            add: (TextField new
                text: ((model at: #searchQuery) asString);
                placeholder: 'Start searching...';
                backgroundColor: '#FAFAFA';
                alignment: #stretch;
                foregroundColor: '#000000';
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #behavior_UserStoppedTypingBehavior.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: ((model at: #performedSearches) asString);
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI BoolToObjectConverterPage.xaml + BoolToObjectConverterViewModel"
SmalltalkMVUApp subclass: #BoolToObjectConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

BoolToObjectConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "MAUI CheckBox starts unchecked → FalseObject (Red). TrueObject=Green FalseObject=Red."
    ^ #{
        #isTrue -> false.
        #status -> ''
    }
]



BoolToObjectConverterPageApp >> objectColor: model [
    <protocol: 'ui-views'>
    "BoolToObjectConverter: true → Green, false → Red."
    ^ ((model at: #isTrue) == true) ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]
]



BoolToObjectConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setBool -> [
            next := model at: #isTrue putImmutable: ((msg at: #value) == true).
            next at: #status putImmutable: (((next at: #isTrue) == true) ifTrue: [ 'True (Green)' ] ifFalse: [ 'False (Red)' ])
        ].
        #setTrueColor -> [
            "MAUI OnButtonClicked sets Ellipse.Fill → ConvertBack updates CheckBox."
            next := model at: #isTrue putImmutable: true.
            next at: #status putImmutable: 'True (Green)'
        ].
        #setFalseColor -> [
            next := model at: #isTrue putImmutable: false.
            next at: #status putImmutable: 'False (Red)'
        ].
        #buttonClicked -> [ model at: #status putImmutable: 'button' ].
        #_ -> [ model ]
    }
]



BoolToObjectConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 5;
        padding: 10;
        backgroundColor: '#FFFFFF';
        add: (Label new
            text: 'The BoolToObjectConverter is a converter that allows users to convert a bool value binding to a specific object. By providing both a TrueObject and a FalseObject in the converter the appropriate object will be used depending on the value of the binding.';
            alignment: #stretch;
            fontSize: 14;
            color: '#1C1C1E';
            yourself);
        add: (Card new
            width: 100;
            height: 100;
            cornerRadius: 50;
            padding: 0;
            borderThickness: 0;
            alignment: #center;
            backgroundColor: (self objectColor: model);
            yourself);
        add: (HorizontalStack new
            spacing: 5;
            alignment: #start;
            add: (CheckBox new
                isChecked: ((model at: #isTrue) == true);
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setBool.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: 'Change bool value to change object.';
                alignment: #start;
                fontSize: 14;
                italic;
                color: '#1C1C1E';
                yourself);
            yourself);
        add: (Label new
            text: 'Or change object to change bool value.';
            fontSize: 14;
            italic;
            color: '#1C1C1E';
            yourself);
        add: (DockPanel new
            equalChildren: true;
            spacing: 5;
            add: (Button new
                text: 'False color';
                padding: 14;
                cornerRadius: 23;
                backgroundColor: '#FF0000';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #setFalseColor ];
                yourself);
            add: (Button new
                text: 'True color';
                padding: 14;
                cornerRadius: 23;
                backgroundColor: '#008000';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #setTrueColor ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI ByteArrayToImageSourceConverterPage.xaml + ByteArrayToImageSourceConverterViewModel"
SmalltalkMVUApp subclass: #ByteArrayToImageSourceConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ByteArrayToImageSourceConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isDownloadingImage -> false.
        #dotNetBotImageByteArray -> ''.
        #labelText -> 'Tap the Download Image Button to download an Image as a byte[]'.
        #status -> ''
    }
]



ByteArrayToImageSourceConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #downloadDotNetBotImage -> [
            | next |
            ((model at: #isDownloadingImage) == true) ifTrue: [ ^ model ].
            (((model at: #dotNetBotImageByteArray) asString) = '') ifFalse: [ ^ model ].
            next := model at: #isDownloadingImage putImmutable: true.
            "Wrap completions in #sampleMsg so AppShellApp forwards into this sample."
            next withCmd: ((Http getBytes: 'https://user-images.githubusercontent.com/13558917/137551073-ac8958bf-83e3-4ae3-8623-4db6dce49d02.png') toCmdKey: #downloadDotNetBotImage onSuccess: [ :body |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #downloadDotNetBotImageLoaded.
                        #payload -> body
                    }
                }
            ] onError: [ :err |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #downloadDotNetBotImageFailed.
                        #error -> err
                    }
                }
            ])
        ].
        #downloadDotNetBotImageLoaded -> [
            | next |
            next := model at: #isDownloadingImage putImmutable: false.
            next := next at: #dotNetBotImageByteArray putImmutable: ('data:image/png;base64,' , ((msg at: #payload) asString)).
            next at: #labelText putImmutable: 'The above image was downloaded as a byte[]'
        ].
        #downloadDotNetBotImageFailed -> [
            | next |
            next := model at: #isDownloadingImage putImmutable: false.
            next at: #status putImmutable: ('Download failed: ' , ((msg at: #error) asString))
        ].
        #_ -> [ model ]
    }
]



ByteArrayToImageSourceConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 20;
        add: (Label new
            text: 'The ByteArrayToImageSourceConverter is a converter that allows the user to convert an incoming value from byte array and returns an object of type ImageSource. This object can then be used as the Source of an Image control.';
            fontSize: 14;
            color: '#888888';
            yourself);
        add: (Image new
            source: ((model at: #dotNetBotImageByteArray) asString);
            height: 75;
            alignment: #center;
            yourself);
        add: (Button new
            text: 'Download Image';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #downloadDotNetBotImage ];
            yourself);
        add: (Label new
            text: ((model at: #labelText) asString);
            alignment: #center;
            fontSize: 14;
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Downloading…';
            alignment: #center;
            fontSize: 14;
            color: '#1976D2';
            opacity: (((model at: #isDownloadingImage) == true) ifTrue: [ 1 ] ifFalse: [ 0 ]);
            yourself);
        yourself
]



"Migrated from MAUI ColorsConverterPage.xaml + ColorsConverterPage.xaml.cs (Picker + ColorTo* converters)"
SmalltalkMVUApp subclass: #ColorsConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ColorsConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    | metrics |
    metrics := 'MediumOrchid' colorConverterMetrics.
    ^ #{
        #colorNames -> ('' mauiColorNames).
        #selectedColor -> 'MediumOrchid'.
        #isPickerOpen -> false.
        #pickerDraft -> 'MediumOrchid'.
        #metrics -> metrics.
        #backgroundColor -> (metrics at: #hex)
    }
]



ColorsConverterPageApp >> applySelectedColor: name model: model [
    <protocol: 'mvu-lifecycle'>
    | next metrics |
    metrics := name asString colorConverterMetrics.
    next := model at: #selectedColor putImmutable: (name asString).
    next := next at: #pickerDraft putImmutable: (name asString).
    next := next at: #metrics putImmutable: metrics.
    ^ next at: #backgroundColor putImmutable: (metrics at: #hex)
]



ColorsConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType next name |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #openColorPicker -> [
            next := model at: #pickerDraft putImmutable: (model at: #selectedColor).
            next at: #isPickerOpen putImmutable: true
        ].
        #selectPickerDraft -> [
            name := (msg at: #value) asString.
            (name = ((model at: #pickerDraft) asString)) ifTrue: [ ^ model ].
            model at: #pickerDraft putImmutable: name
        ].
        #confirmColorPicker -> [
            next := self applySelectedColor: (model at: #pickerDraft) model: model.
            next at: #isPickerOpen putImmutable: false
        ].
        #closeColorPicker -> [ model at: #isPickerOpen putImmutable: false ].
        #selectColor -> [
            "Inline ListView / remigrate Picker onSelect."
            self applySelectedColor: (msg at: #value) model: model
        ].
        #_ -> [ model ]
    }
]



ColorsConverterPageApp >> colorPickerSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Card new
        width: 300;
        backgroundColor: '#FFFFFF';
        cornerRadius: 14;
        padding: 8;
        add: (VerticalStack new
            spacing: 8;
            alignment: #stretch;
            add: (ScrollView new
                height: 320;
                add: (ListView new
                    items: (model at: #colorNames);
                    selectedItem: (model at: #pickerDraft);
                    spacing: 0;
                    onSelect: [ :item |
                        dispatch value: #{
                            #type -> #selectPickerDraft.
                            #value -> (item asString)
                        }
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Done';
                padding: 14;
                cornerRadius: 10;
                backgroundColor: '#E5E5EA';
                foregroundColor: '#1C1C1E';
                alignment: #stretch;
                onTap: [ dispatch value: #confirmColorPicker ];
                yourself);
            yourself);
        yourself
]



ColorsConverterPageApp >> metricsBody: model [
    <protocol: 'ui-views'>
    | m |
    m := model at: #metrics.
    ^ VerticalStack new
        spacing: 10;
        add: (Spacer new
            height: 100;
            minLength: 100;
            backgroundColor: (model at: #backgroundColor);
            yourself);
        add: (Label new
            text: ('The RGB value of selected color is: ' , ((m at: #rgb) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The RGBA value of selected color is: ' , ((m at: #rgba) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The HEX value of selected color is: ' , ((m at: #hex) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The HEX RGBa value of selected color is: ' , ((m at: #hexRgba) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The CMYK value of selected color is: ' , ((m at: #cmyk) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The CMYKa value of selected color is: ' , ((m at: #cmyka) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The HSL value of selected color is: ' , ((m at: #hsl) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The HSLa value of selected color is: ' , ((m at: #hsla) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The Black key value of selected color is: ' , ((m at: #blackKey) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The byte alpha value of selected color is: ' , ((m at: #byteAlpha) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The byte red value of selected color is: ' , ((m at: #byteRed) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The byte green value of selected color is: ' , ((m at: #byteGreen) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The byte blue value of selected color is: ' , ((m at: #byteBlue) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The Percent Cyan value of selected color is: ' , ((m at: #percentCyan) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The Percent Magenta value of selected color is: ' , ((m at: #percentMagenta) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The Percent Yellow value of selected color is: ' , ((m at: #percentYellow) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The Degree Hue value of selected color is: ' , ((m at: #degreeHue) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The color to monochrome black or white?: ' , ((m at: #blackOrWhite) asString));
            color: '#888888';
            yourself);
        add: (Label new
            text: ('The Color For Text is: ' , ((m at: #colorForText) asString));
            color: (m at: #colorForTextHex);
            backgroundColor: (model at: #backgroundColor);
            yourself);
        add: (Label new
            text: ('The color to grayscale is: ' , ((m at: #grayscale) asString));
            color: (m at: #grayscaleHex);
            backgroundColor: (model at: #backgroundColor);
            yourself);
        add: (Label new
            text: ('Inverse color is: ' , ((m at: #inverse) asString));
            color: (m at: #inverseHex);
            backgroundColor: (model at: #backgroundColor);
            yourself);
        yourself
]



ColorsConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | page |
    page := ScrollView new
        add: (VerticalStack new
            spacing: 10;
            padding: 12;
            add: (Button new
                text: ((model at: #selectedColor) asString);
                padding: 12;
                cornerRadius: 8;
                backgroundColor: '#F2F2F7';
                foregroundColor: '#1C1C1E';
                alignment: #stretch;
                onTap: [ dispatch value: #openColorPicker ];
                yourself);
            add: (self metricsBody: model);
            yourself);
        yourself.
    ((model at: #isPickerOpen) == true) ifFalse: [ ^ page ].
    ^ Overlay new
        add: page;
        add: (ModalLayer new
            backgroundColor: '#66000000';
            add: (self colorPickerSheet: model dispatch: dispatch);
            yourself);
        yourself
]



"Migrated from MAUI CompareConverterPage.xaml + CompareConverterViewModel"
SmalltalkMVUApp subclass: #CompareConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

CompareConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #sliderValue -> 0.5 }
]



CompareConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setSliderValue -> [ model at: #sliderValue putImmutable: (msg at: #value) ].
        #_ -> [ model ]
    }
]



CompareConverterPageApp >> compareBackgroundFor: value [
    <protocol: 'mvu-lifecycle'>
    "MAUI CompareDoubleToColorConverter: Greater than 5 → LightGreen, else PaleVioletRed."
    ^ ((value asNumber) > 5) ifTrue: [ '#90EE90' ] ifFalse: [ '#DB7093' ]
]



CompareConverterPageApp >> compareBoolFor: value [
    <protocol: 'mvu-lifecycle'>
    "MAUI CompareConverter GreaterOrEqual ComparingValue=5 → True/False."
    ^ ((value asNumber) >= 5) ifTrue: [ true ] ifFalse: [ false ]
]



CompareConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 20;
        padding: 12;
        add: (Label new
            text: 'The CompareConverter is a Converter that converts an object of a type implementing IComparable, and returns the comparison result as a bool if no objects were specified through the TrueObject and/or FalseObject properties. If values are assigned to the TrueObject and/or FalseObject properties, the CompareConverter returns the respective object assigned.';
            color: '#888888';
            yourself);
        add: (Slider new
            value: (model at: #sliderValue);
            min: 0;
            max: 10;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setSliderValue.
                    #value -> val
                }
            ];
            yourself);
        add: (Label new
            text: 'The background of this label will be green if the value of the slider is greater than 50%, and red otherwise.';
            padding: 4;
            color: '#000000';
            backgroundColor: (self compareBackgroundFor: (model at: #sliderValue));
            yourself);
        add: (Label new
            text: 'The following label will show whether the value of the slider is greater than or equal to 50%:';
            color: '#888888';
            yourself);
        add: (Label new
            text: ((self compareBoolFor: (model at: #sliderValue)) asString);
            color: '#1C1C1E';
            yourself);
        yourself
]



"Migrated from MAUI DateTimeOffsetConverterPage.xaml + DateTimeOffsetConverterViewModel"
SmalltalkMVUApp subclass: #DateTimeOffsetConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

DateTimeOffsetConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #theDate -> ('' todayDateString) }
]



DateTimeOffsetConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setTheDate -> [ model at: #theDate putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



DateTimeOffsetConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 0;
        add: (Label new
            text: 'The DatePicker below is bound to a Property of type DateTimeOffset.';
            padding: 16;
            alignment: #center;
            bold;
            color: '#1C1C1E';
            yourself);
        add: (DatePicker new
            value: ((model at: #theDate) asString);
            alignment: #center;
            width: 260;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setTheDate.
                    #value -> val
                }
            ];
            yourself);
        add: (Label new
            text: ((model at: #theDate) asString asDateTimeOffsetDisplay);
            padding: 16;
            alignment: #center;
            bold;
            color: '#1C1C1E';
            yourself);
        yourself
]



"Migrated from MAUI DoubleToIntConverterPage.xaml + DoubleToIntConverterViewModel"
SmalltalkMVUApp subclass: #DoubleToIntConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

DoubleToIntConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #input -> '' }
]



DoubleToIntConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setInput -> [ model at: #input putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



DoubleToIntConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        alignment: #stretch;
        add: (Label new
            text: 'The DoubleToIntConverter is a converter that allows users to convert an incoming double value to an int. Optionally the user can provide a multiplier to the conversion through the Ratio property.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Please enter a decimal Number';
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #input) asString);
            backgroundColor: '#FFFFFF';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setInput.
                    #value -> val
                }
            ];
            placeholder: 'Example 2.3';
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: ((((model at: #input) asNumber) doubleToIntRatio: 1) asString);
            padding: 7;
            color: '#888888';
            yourself);
        yourself
]



"Migrated from MAUI EnumToBoolConverterPage.xaml + EnumToBoolConverterViewModel"
SmalltalkMVUApp subclass: #EnumToBoolConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

EnumToBoolConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #platforms -> ('' mauiDevicePlatformNames).
        #selectedPlatform -> ('' mauiDefaultDevicePlatform)
    }
]



EnumToBoolConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #selectPlatform -> [ model at: #selectedPlatform putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



EnumToBoolConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | platform |
    platform := (model at: #selectedPlatform) asString.
    ^ VerticalStack new
        spacing: 12;
        add: (Label new
            text: 'EnumToBoolConverter converts an Enum to corresponding boolean value.';
            alignment: #center;
            color: #black;
            yourself);
        add: (Label new
            text: '👇 Change the Picker value to see the below Label Text change.';
            color: #black;
            yourself);
        add: (Picker new
            items: (model at: #platforms);
            selectedItem: platform;
            onSelect: [ :item |
                dispatch value: #{
                    #type -> #selectPlatform.
                    #value -> (item asString)
                }
            ];
            yourself);
        add: (Label new
            text: 'This text is visible when the Picker value is Android or iOS.';
            color: #black;
            visible: (platform enumToBoolTrueValues: #( 'Android' 'iOS' ));
            yourself);
        add: (Label new
            text: 'This text is visible when the Picker value is MacCatalyst or WinUI.';
            color: #black;
            visible: (platform enumToBoolTrueValues: #( 'MacCatalyst' 'WinUI' ));
            yourself);
        add: (Label new
            text: 'This text is visible when the Picker value is WinUI.';
            color: #black;
            visible: (platform enumToBoolTrueValues: #( 'WinUI' ));
            yourself);
        yourself
]



"Migrated from MAUI EnumToIntConverterPage.xaml + EnumToIntConverterViewModel"
SmalltalkMVUApp subclass: #EnumToIntConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

EnumToIntConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #allStates -> ('' mauiIssueStateNames).
        #selectedState -> 'None'
    }
]



EnumToIntConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #selectState -> [ model at: #selectedState putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



EnumToIntConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | state |
    state := (model at: #selectedState) asString.
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        add: (Label new
            text: 'The EnumToIntConverter is a converter that allows users to convert a standard enum (extending int) to its underlying primitive int type.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Selecting a value from the picker will change the enum property in the view model';
            color: '#888888';
            yourself);
        add: (Picker new
            items: (model at: #allStates);
            selectedItem: state;
            onSelect: [ :item |
                dispatch value: #{
                    #type -> #selectState.
                    #value -> (item asString)
                }
            ];
            yourself);
        add: (Label new
            text: 'The label below binds to the same enum property. The Picker and the label both use EnumToIntConverter, so the view model needs no int property.';
            color: '#888888';
            yourself);
        add: (Label new
            text: ((state enumToIntIn: (model at: #allStates)) asString);
            color: '#888888';
            yourself);
        yourself
]



"Migrated from MAUI ImageResourceConverterPage.xaml + ImageResourceConverterViewModel"
SmalltalkMVUApp subclass: #ImageResourceConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ImageResourceConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #xamarinImageResource -> 'XCT.png'.
        #mauiImageResource -> 'MCT.png'
    }
]



ImageResourceConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



ImageResourceConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 8;
        add: (Label new
            text: 'ImageResourceConverter converts embedded image resource ID to it ImageSource';
            alignment: #center;
            color: '#888888';
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Image new
                source: ((model at: #xamarinImageResource) asString asImageResourceFileName);
                width: 150;
                height: 150;
                alignment: #end;
                yourself);
            add: (Label new
                text: '➡️';
                alignment: #center;
                fontSize: 24;
                color: '#888888';
                yourself);
            add: (Image new
                source: ((model at: #mauiImageResource) asString asImageResourceFileName);
                width: 150;
                height: 150;
                alignment: #start;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI IndexToArrayItemConverterPage.xaml + IndexToArrayItemConverterViewModel"
SmalltalkMVUApp subclass: #IndexToArrayItemConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IndexToArrayItemConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #selectedIndex -> 0.
        #stringArray -> #(
            'Value 0'
            'Value 1'
            'Value 2'
            'Value 3'
            'Value 4'
            'Value 5'
            'Value 6'
            'Value 7'
        )
    }
]



IndexToArrayItemConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType idx |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setSelectedIndex -> [ model at: #selectedIndex putImmutable: ((msg at: #value) asNumber) ].
        #selectArrayItem -> [
            idx := ((msg at: #value) asString) arrayItemIndexIn: (model at: #stringArray).
            model at: #selectedIndex putImmutable: idx
        ].
        #_ -> [ model ]
    }
]



IndexToArrayItemConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | idx items |
    idx := (model at: #selectedIndex) asNumber.
    items := model at: #stringArray.
    ^ VerticalStack new
        spacing: 8;
        add: (Label new
            text: 'The IndexToArrayItemConverter is a converter that allows users to convert a int value binding to an item in an array. The int value being data bound represents the indexer used to access the array. The array is passed in through the ConverterParameter.';
            alignment: #stretch;
            color: #black;
            yourself);
        add: (Label new
            text: 'Change SelectedIndex to change SelectedItem';
            padding: 0;
            italic;
            color: #black;
            yourself);
        add: (HorizontalStack new
            spacing: 12;
            add: (Stepper new
                value: idx;
                min: 0;
                max: 7;
                increment: 1;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setSelectedIndex.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: ('Selected index: ' , (idx asString));
                alignment: #center;
                bold;
                color: #black;
                yourself);
            yourself);
        add: (Label new
            text: 'Change SelectedItem to change SelectedIndex';
            padding: 0;
            italic;
            color: #black;
            yourself);
        add: (ListView new
            items: items;
            selectedItem: (idx indexToArrayItem: items);
            spacing: 0;
            onSelect: [ :item |
                dispatch value: #{
                    #type -> #selectArrayItem.
                    #value -> (item asString)
                }
            ];
            yourself);
        yourself
]



"Migrated from MAUI IntToBoolConverterPage.xaml + IntToBoolConverterViewModel"
SmalltalkMVUApp subclass: #IntToBoolConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IntToBoolConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #number -> '' }
]



IntToBoolConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setNumber -> [ model at: #number putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IntToBoolConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        alignment: #stretch;
        add: (Label new
            text: 'The IntToBoolConverter is a converter that allows users to convert an incoming int value to a bool. If the incoming int value is 0, it will be converted to false. Any other incoming value will be converted to true.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Enter 0 for False or any other integer for True';
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #number) asString);
            backgroundColor: '#FFFFFF';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setNumber.
                    #value -> val
                }
            ];
            placeholder: '0 for false other for true';
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: ((((model at: #number) asNumber) asIntToBool) asString);
            padding: 7;
            color: '#888888';
            yourself);
        yourself
]



"Migrated from MAUI InvertedBoolConverterPage.xaml + InvertedBoolConverterViewModel"
SmalltalkMVUApp subclass: #InvertedBoolConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

InvertedBoolConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #isToggled -> false }
]



InvertedBoolConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setIsToggled -> [ model at: #isToggled putImmutable: (msg at: #value) ].
        #_ -> [ model ]
    }
]



InvertedBoolConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        alignment: #stretch;
        add: (Label new
            text: 'The InvertedBoolConverter is a converter that allows users to convert a bool value binding to its inverted value.';
            color: '#888888';
            yourself);
        add: (HorizontalStack new
            spacing: 10;
            alignment: #center;
            add: (Switch new
                isOn: (model at: #isToggled);
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsToggled.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        add: (Label new
            text: 'The following switch represents the opposite bool of the above switch';
            color: '#888888';
            yourself);
        add: (HorizontalStack new
            spacing: 10;
            alignment: #center;
            add: (Switch new
                isOn: ((model at: #isToggled) not);
                enabled: false;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI IsEqualConverterPage.xaml + IsEqualConverterViewModel"
SmalltalkMVUApp subclass: #IsEqualConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsEqualConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #inputValue -> '' }
]



IsEqualConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setInputValue -> [ model at: #inputValue putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IsEqualConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | equal |
    equal := ((model at: #inputValue) asString) isEqualTo: 'MAUI'.
    ^ VerticalStack new
        spacing: 10;
        add: (Label new
            text: 'The IsEqualConverter is a converter that allows users to convert any value binding to a bool depending on whether or not it is equal to a different value. The initial binding contains the object that will be compared and the ConverterParameter contains the object to compare it to.';
            color: #black;
            yourself);
        add: (TextField new
            text: ((model at: #inputValue) asString);
            padding: 0;
            backgroundColor: '#FFFFFF';
            alignment: #stretch;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setInputValue.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: 'Does the entry text equal "MAUI"?';
            color: #black;
            yourself);
        add: (Label new
            text: (equal ifTrue: [ 'Yes, it does!' ] ifFalse: [ 'No, it doesn''t' ]);
            alignment: #stretch;
            fontSize: 24;
            color: (equal ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]);
            yourself);
        yourself
]



"Migrated from MAUI IsListNotNullOrEmptyConverterPage.xaml + IsListNotNullOrEmptyConverterViewModel"
SmalltalkMVUApp subclass: #IsListNotNullOrEmptyConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsListNotNullOrEmptyConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #stringItemSource -> #(
            'Item 0'
            'Item 1'
            'Item 2'
            'Item 3'
            'Item 4'
            'Item 5'
        ).
        #status -> ''
    }
]



IsListNotNullOrEmptyConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #clearCollection -> [ model at: #stringItemSource putImmutable: #( ) ].
        #_ -> [ model ]
    }
]



IsListNotNullOrEmptyConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        add: (Label new
            text: 'The IsListNotNullOrEmptyConverter is a converter that allows users to convert an incoming binding that implements IEnumerable to a bool value. This value represents if the incoming binding value is not null or an empty list.';
            color: '#888888';
            yourself);
        add: (Spacer new
            height: 20;
            backgroundColor: #transparent;
            minLength: 20;
            yourself);
        add: (Label new
            text: 'The label below is True when the list is not null and not empty';
            color: '#888888';
            yourself);
        add: (Label new
            text: (((model at: #stringItemSource) notEmpty) asString);
            bold;
            color: #red;
            yourself);
        add: (Button new
            text: 'Clear List';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #clearCollection ];
            yourself);
        add: (ListView new
            items: (model at: #stringItemSource);
            spacing: 8;
            yourself);
        yourself
]



"Migrated from MAUI IsListNullOrEmptyConverterPage.xaml + IsListNullOrEmptyConverterViewModel"
SmalltalkMVUApp subclass: #IsListNullOrEmptyConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsListNullOrEmptyConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #stringItemSource -> #(
            'Item 0'
            'Item 1'
            'Item 2'
            'Item 3'
            'Item 4'
            'Item 5'
        ).
        #status -> ''
    }
]



IsListNullOrEmptyConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #clearCollection -> [ model at: #stringItemSource putImmutable: #( ) ].
        #_ -> [ model ]
    }
]



IsListNullOrEmptyConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        add: (Label new
            text: 'The IsListNullOrEmptyConverter is a converter that allows users to convert an incoming binding that implements IEnumerable to a bool value. This value represents if the incoming binding value is null or an empty list.';
            color: '#888888';
            yourself);
        add: (Spacer new
            height: 20;
            backgroundColor: #transparent;
            minLength: 20;
            yourself);
        add: (Label new
            text: 'The label below is True when the list is null or empty';
            color: '#888888';
            yourself);
        add: (Label new
            text: (((model at: #stringItemSource) isEmpty) asString);
            bold;
            color: #red;
            yourself);
        add: (Button new
            text: 'Clear List';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            alignment: #stretch;
            onTap: [ dispatch value: #clearCollection ];
            yourself);
        add: (ListView new
            items: (model at: #stringItemSource);
            spacing: 8;
            yourself);
        yourself
]



"Migrated from MAUI IsNotEqualConverterPage.xaml + IsNotEqualConverterViewModel"
SmalltalkMVUApp subclass: #IsNotEqualConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsNotEqualConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #inputValue -> '' }
]



IsNotEqualConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setInputValue -> [ model at: #inputValue putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IsNotEqualConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | equal |
    equal := ((model at: #inputValue) asString) isEqualTo: 'MAUI'.
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        alignment: #stretch;
        add: (Label new
            text: 'The IsNotEqualConverter is a converter that allows users to convert any value binding to a boolean depending on whether or not it is equal to a different value. The initial binding contains the object that will be compared and the ConverterParameter contains the object to compare it to.';
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #inputValue) asString);
            padding: 0;
            backgroundColor: '#FFFFFF';
            alignment: #stretch;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setInputValue.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: 'Does the entry text not equal "MAUI"?';
            color: #black;
            yourself);
        add: (Label new
            text: (equal ifTrue: [ 'No, it does not' ] ifFalse: [ 'Yes, it does!' ]);
            alignment: #stretch;
            fontSize: 24;
            color: (equal ifTrue: [ '#FF0000' ] ifFalse: [ '#008000' ]);
            yourself);
        yourself
]



"Migrated from MAUI IsNotNullConverterPage.xaml + IsNotNullConverterViewModel"
SmalltalkMVUApp subclass: #IsNotNullConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsNotNullConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #intCheck -> 0.
        #listCheck -> nil.
        #stringCheck -> nil.
        #objectCheck -> nil
    }
]



IsNotNullConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



IsNotNullConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 8;
        add: (Label new
            text: 'The IsNotNullConverter is a converter that allows users to convert an incoming `object?` to a `bool`. If the incoming `object?` is not `null`, it will be converted to `true`. Any other incoming value will be converted to `false`.';
            color: '#888888';
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'Type';
                alignment: #start;
                bold;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Is Default Value Not Null?';
                alignment: #start;
                bold;
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'int';
                alignment: #start;
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #intCheck) notNil) asString);
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'List<string>?';
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #listCheck) notNil) asString);
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'string?';
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #stringCheck) notNil) asString);
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'object?';
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #objectCheck) notNil) asString);
                color: '#888888';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI IsNullConverterPage.xaml + IsNullConverterViewModel"
SmalltalkMVUApp subclass: #IsNullConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsNullConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #intCheck -> 0.
        #listCheck -> nil.
        #stringCheck -> nil.
        #objectCheck -> nil
    }
]



IsNullConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



IsNullConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 8;
        add: (Label new
            text: 'The IsNullConverter is a converter that allows users to convert an incoming `object?` to a `bool`. If the incoming `object?` is `null`, it will be converted to `true`. Any other incoming value will be converted to `false`.';
            color: '#888888';
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'Type';
                alignment: #start;
                bold;
                color: '#888888';
                yourself);
            add: (Label new
                text: 'Is Default Value Null?';
                alignment: #start;
                bold;
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'int';
                alignment: #start;
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #intCheck) isNil) asString);
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'List<string>?';
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #listCheck) isNil) asString);
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'string?';
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #stringCheck) isNil) asString);
                color: '#888888';
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Label new
                text: 'object?';
                color: '#888888';
                yourself);
            add: (Label new
                text: (((model at: #objectCheck) isNil) asString);
                color: '#888888';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI IsStringNotNullOrEmptyConverterPage.xaml + IsStringNotNullOrEmptyConverterViewModel"
SmalltalkMVUApp subclass: #IsStringNotNullOrEmptyConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsStringNotNullOrEmptyConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #labelText -> '' }
]



IsStringNotNullOrEmptyConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setLabelText -> [ model at: #labelText putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IsStringNotNullOrEmptyConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 16;
        alignment: #stretch;
        add: (Label new
            text: 'The IsStringNotNullOrEmptyConverter is a converter that allows users to convert an incoming string binding to a bool value. This value represents if the incoming string binding value is not null or empty using string.IsNullOrEmpty.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Enter text into the Entry, below. If the text is not null or empty, the value will be true.';
            bold;
            color: '#888888';
            yourself);
        add: (Label new
            text: 'The converter''s result can also be bound to a nullable bool (bool?). This label shows only while the result is true.';
            visible: (((model at: #labelText) asString) notNullOrEmpty);
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #labelText) asString);
            backgroundColor: '#FFFFFF';
            alignment: #stretch;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setLabelText.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: ((((model at: #labelText) asString) notNullOrEmpty) asString);
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI IsStringNotNullOrWhiteSpaceConverterPage.xaml + IsStringNotNullOrWhiteSpaceConverterViewModel"
SmalltalkMVUApp subclass: #IsStringNotNullOrWhiteSpaceConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsStringNotNullOrWhiteSpaceConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #labelText -> '' }
]



IsStringNotNullOrWhiteSpaceConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setLabelText -> [ model at: #labelText putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IsStringNotNullOrWhiteSpaceConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 16;
        alignment: #stretch;
        add: (Label new
            text: 'The IsStringNotNullOrWhiteSpaceConverter is a converter that allows users to convert an incoming string binding to a bool value. This value represents if the incoming string binding value is not null or white space using string.IsNullOrWhiteSpace.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Enter text into the Entry, below. If the text is not null or white space, the value will be true.';
            bold;
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #labelText) asString);
            backgroundColor: '#FFFFFF';
            alignment: #stretch;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setLabelText.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: ((((model at: #labelText) asString) notNullOrWhiteSpace) asString);
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI IsStringNullOrEmptyConverterPage.xaml + IsStringNullOrEmptyConverterViewModel"
SmalltalkMVUApp subclass: #IsStringNullOrEmptyConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsStringNullOrEmptyConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #labelText -> '' }
]



IsStringNullOrEmptyConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setLabelText -> [ model at: #labelText putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IsStringNullOrEmptyConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 16;
        alignment: #stretch;
        add: (Label new
            text: 'The IsStringNullOrEmptyConverter is a converter that allows users to convert an incoming string binding to a bool value. This value represents if the incoming string binding value is null or empty using string.IsNullOrEmpty.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Enter text into the Entry, below. If the text is null or empty, the value will be true.';
            bold;
            color: '#888888';
            yourself);
        add: (Label new
            text: 'The converter''s result can also be bound to a nullable bool (bool?). This label shows only while the result is true.';
            visible: (((model at: #labelText) asString) isNullOrEmpty);
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #labelText) asString);
            backgroundColor: '#FFFFFF';
            alignment: #stretch;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setLabelText.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: ((((model at: #labelText) asString) isNullOrEmpty) asString);
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI IsStringNullOrWhiteSpaceConverterPage.xaml + IsStringNullOrWhiteSpaceConverterViewModel"
SmalltalkMVUApp subclass: #IsStringNullOrWhiteSpaceConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

IsStringNullOrWhiteSpaceConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #labelText -> '' }
]



IsStringNullOrWhiteSpaceConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setLabelText -> [ model at: #labelText putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



IsStringNullOrWhiteSpaceConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 16;
        alignment: #stretch;
        add: (Label new
            text: 'The IsStringNullOrWhiteSpaceConverter is a converter that allows users to convert an incoming string binding to a bool value. This value represents if the incoming string binding value is null or white space using string.IsNullOrWhiteSpace.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Enter text into the Entry, below. If the text is null or white space, the value will be true.';
            bold;
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #labelText) asString);
            backgroundColor: '#FFFFFF';
            alignment: #stretch;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setLabelText.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: ((((model at: #labelText) asString) isNullOrWhiteSpace) asString);
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI ItemTappedEventArgsConverterPage.xaml + ItemTappedEventArgsConverterViewModel"
SmalltalkMVUApp subclass: #ItemTappedEventArgsConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ItemTappedEventArgsConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #itemSelected -> nil.
        #items -> #( 'John Doe' 'Jane Doe' 'Joe Doe' ).
        #status -> ''
    }
]



ItemTappedEventArgsConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #itemTapped -> [
            | next name |
            name := (msg at: #value) asString.
            name := (name == nil) ifTrue: [ '' ] ifFalse: [ name ].
            next := (name == '') ifTrue: [ model at: #status putImmutable: 'Item Tapped (no item)' ] ifFalse: [
                | n |
                n := model at: #itemSelected putImmutable: nil.
                n at: #status putImmutable: (('Item Tapped: ' , name) , ' — Ok')
            ].
            next
        ].
        #_ -> [ model ]
    }
]



ItemTappedEventArgsConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 12;
        add: (Label new
            text: 'The ItemTappedEventArgsConverter is a converter that allows users to extract the Item value from an ItemTappedEventArgs object. It can subsequently be used in combination with EventToCommandBehavior.';
            color: '#888888';
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            color: '#1C1C1E';
            yourself);
        add: (ListView new
            items: (model at: #items);
            backgroundColor: #transparent;
            spacing: 8;
            selectedItem: (model at: #itemSelected);
            onSelect: [ :item |
                dispatch value: #{
                    #type -> #itemTapped.
                    #value -> (item asString)
                }
            ];
            yourself);
        yourself
]



"Migrated from MAUI ListToStringConverterPage.xaml + ListToStringConverterViewModel"
SmalltalkMVUApp subclass: #ListToStringConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ListToStringConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #itemSource -> #( 'This' 'Is' 'The' 'ListToStringConverter' ) }
]



ListToStringConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



ListToStringConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 16;
        add: (Label new
            text: 'The ListToStringConverter is a converter that allows users to convert an incoming binding that implements IEnumerable to a single string value. The Separator property is used to join the items in the IEnumerable.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Output:';
            color: '#888888';
            yourself);
        add: (Label new
            text: ((model at: #itemSource) listToStringSeparator: ' ');
            color: '#888888';
            yourself);
        yourself
]



"Migrated from MAUI MathExpressionConverterPage.xaml + MathExpressionConverterViewModel"
SmalltalkMVUApp subclass: #MathExpressionConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MathExpressionConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #sliderValue -> 50 }
]



MathExpressionConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setSliderValue -> [ model at: #sliderValue putImmutable: ((msg at: #value) asNumber) ].
        #_ -> [ model ]
    }
]



MathExpressionConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 20;
        spacing: 20;
        add: (Label new
            text: 'This sample demonstrates the use of the MathExpressionConverter. It utilizes the converter to perform various math operations on the steppers value.';
            alignment: #center;
            color: #black;
            yourself);
        add: (Label new
            text: ((model at: #sliderValue) asString);
            alignment: #center;
            color: #black;
            yourself);
        add: (Stepper new
            value: (model at: #sliderValue);
            min: 1;
            max: 100;
            increment: 1;
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setSliderValue.
                    #value -> val
                }
            ];
            yourself);
        add: (Label new
            text: ('Divided by 2 equals: ' , ((((model at: #sliderValue) asNumber) mathExpression: 'x/2') asString));
            alignment: #center;
            color: #black;
            yourself);
        add: (Label new
            text: ('Multiplied by 5 equals: ' , ((((model at: #sliderValue) asNumber) mathExpression: 'x*5') asString));
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI MultiConverterPage.xaml + MultiConverterViewModel"
SmalltalkMVUApp subclass: #MultiConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MultiConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #enteredName -> 'Steven' }
]



MultiConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setEnteredName -> [ model at: #enteredName putImmutable: ((msg at: #value) asString) ].
        #_ -> [ model ]
    }
]



MultiConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 20;
        spacing: 20;
        add: (Label new
            text: 'This sample demonstrates how to use the MultiConverter with the IsNotEqualConverter and the TextCaseConverter. It converts the entered text to Upper Case and checks that it is Not Equal to the string ''MAUI''.';
            color: #black;
            yourself);
        add: (TextField new
            text: ((model at: #enteredName) asString);
            backgroundColor: '#FFFFFF';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setEnteredName.
                    #value -> val
                }
            ];
            foregroundColor: '#1C1C1E';
            yourself);
        add: (Label new
            text: (((model at: #enteredName) asString) asUppercase);
            alignment: #center;
            color: #black;
            yourself);
        add: (Label new
            text: ((((((model at: #enteredName) asString) asUppercase) isEqualTo: 'MAUI') not) asString);
            alignment: #center;
            color: #black;
            yourself);
        add: (VerticalStack new
            padding: 30;
            spacing: 25;
            add: (Button new
                text: 'This button does nothing. A MultiBinding keeps it disabled: VariableMultiValueConverter (All) gets two InvertedBoolConverter results, and both are false.';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                enabled: false;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MultiMathExpressionConverterPage.xaml + MultiMathExpressionConverterViewModel"
SmalltalkMVUApp subclass: #MultiMathExpressionConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MultiMathExpressionConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #x0 -> 10.
        #x1 -> 20.
        #x2 -> 30.
        #status -> ''
    }
]



MultiMathExpressionConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setX0 -> [ model at: #x0 putImmutable: ((msg at: #value) asNumber) ].
        #setX1 -> [ model at: #x1 putImmutable: ((msg at: #value) asNumber) ].
        #setX2 -> [ model at: #x2 putImmutable: ((msg at: #value) asNumber) ].
        #_ -> [ model ]
    }
]



MultiMathExpressionConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | sum ok |
    sum := ('x0 + x1 + x2' multiMathValues: ((((#( ) addImmutable: ((model at: #x0) asNumber)) addImmutable: ((model at: #x1) asNumber)) addImmutable: ((model at: #x2) asNumber))).
    ok := ('x0 + x1 + x2 >= 60' multiMathValues: ((((#( ) addImmutable: ((model at: #x0) asNumber)) addImmutable: ((model at: #x1) asNumber)) addImmutable: ((model at: #x2) asNumber))).
    ^ VerticalStack new
        padding: 20;
        spacing: 40;
        add: (VerticalStack new
            spacing: 20;
            add: (Label new text: 'This sample demonstrates the use of the MultiMathExpressionConverter. It utilizes the converter to perform various math operations of multiple variables.'; color: #black; yourself);
            add: (HorizontalStack new
                spacing: 12;
                add: (TextField new
                    text: (model at: #x0) asString;
                    backgroundColor: '#FFFFFF';
                    alignment: #center;
                    onChange: [ :val | dispatch value: #{ #type -> #setX0. #value -> val } ];
                    foregroundColor: '#1C1C1E';
                    yourself);
                add: (Label new text: '+'; alignment: #center; color: #black; yourself);
                add: (TextField new
                    text: (model at: #x1) asString;
                    backgroundColor: '#FFFFFF';
                    alignment: #center;
                    onChange: [ :val | dispatch value: #{ #type -> #setX1. #value -> val } ];
                    foregroundColor: '#1C1C1E';
                    yourself);
                add: (Label new text: '+'; alignment: #center; color: #black; yourself);
                add: (TextField new
                    text: (model at: #x2) asString;
                    backgroundColor: '#FFFFFF';
                    alignment: #center;
                    onChange: [ :val | dispatch value: #{ #type -> #setX2. #value -> val } ];
                    foregroundColor: '#1C1C1E';
                    yourself);
                add: (Label new text: '='; alignment: #center; color: #black; yourself);
                add: (Label new text: sum asString; alignment: #center; color: #black; yourself);
                yourself);
            yourself);
        add: (Label new
            text: (ok ifTrue: [ 'Valid: Value greater than or equal to 60' ] ifFalse: [ 'Error: Value not greater than or equal to 60' ]);
            alignment: #center;
            color: (ok ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]);
            yourself);
        yourself
]



"Migrated from MAUI SelectedItemEventArgsConverterPage.xaml + SelectedItemEventArgsConverterViewModel"
SmalltalkMVUApp subclass: #SelectedItemEventArgsConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

SelectedItemEventArgsConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #itemSelected -> ''.
        #labelText -> 'This label will display the selected item'.
        #stringItemSource -> #(
            'Item 0'
            'Item 1'
            'Item 2'
            'Item 3'
            'Item 4'
            'Item 5'
        ).
        #status -> ''
    }
]



SelectedItemEventArgsConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #handleItemSelected -> [
            | next text |
            text := (msg at: #value).
            next := (text == nil) ifTrue: [ model ] ifFalse: [
                (model at: #labelText putImmutable: (text asString , ' has been selected')) at: #itemSelected putImmutable: ''
            ]
        ].
        #_ -> [ model ]
    }
]



SelectedItemEventArgsConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 12;
        add: (Label new
            text: 'The SelectedItemEventArgsConverter is a converter that allows users to extract the SelectedItem value from an SelectedItemChangedEventArgs object. It can subsequently be used in combination with EventToCommandBehavior.';
            color: '#888888';
            yourself);
        add: (Label new
            text: ((model at: #labelText) asString);
            color: '#1C1C1E';
            yourself);
        add: (ListView new
            items: (model at: #stringItemSource);
            backgroundColor: #transparent;
            spacing: 8;
            selectedItem: (model at: #itemSelected);
            onSelect: [ :item |
                dispatch value: #{
                    #type -> #handleItemSelected.
                    #value -> (item asString)
                }
            ];
            yourself);
        yourself
]



"Migrated from MAUI StateToBooleanConverterPage.xaml + StateToBooleanConverterViewModel"
SmalltalkMVUApp subclass: #StateToBooleanConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

StateToBooleanConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #layoutState -> 'None' }
]



StateToBooleanConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #changeLayout -> [
            | state |
            state := (model at: #layoutState) asString.
            state := (state == 'Success') ifTrue: [ 'None' ] ifFalse: [ 'Success' ].
            model at: #layoutState putImmutable: state
        ].
        #_ -> [ model ]
    }
]



StateToBooleanConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        alignment: #start;
        add: (Label new
            text: 'The StateToBooleanConverter is a one way converter that returns a boolean result based on whether the supplied value is of a specific LayoutState.';
            alignment: #center;
            color: #black;
            yourself);
        add: (Button new
            text: 'Change LayoutState';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #changeLayout ];
            yourself);
        add: (Label new
            text: ('The supplied value of LayoutState is Success: ' , ((((model at: #layoutState) asString) isEqualTo: 'Success') asString));
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI StringToListConverterPage.xaml + StringToListConverterViewModel"
SmalltalkMVUApp subclass: #StringToListConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

StringToListConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #labelText -> 'Item 1,Item 2,Item 3' }
]



StringToListConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setLabelText -> [ model at: #labelText putImmutable: (msg at: #value) ].
        #_ -> [ model ]
    }
]



StringToListConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 8;
        add: (Label new
            text: 'The StringToListConverter splits a string into an array of substrings. This page sets its Separators to '','', ''.'' and '';'' and removes empty entries.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'Enter some text separated by '','' or ''.'' or '';''';
            bold;
            color: #black;
            yourself);
        add: (TextField new
            text: ((model at: #labelText) asString);
            backgroundColor: '#FAFAFA';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setLabelText.
                    #value -> val
                }
            ];
            placeholder: 'Enter some text separated by '','' or ''.'' or '';''';
            fontSize: 12;
            foregroundColor: '#000000';
            yourself);
        add: (ListView new
            items: ((model at: #labelText) asString stringToListSeparators: #( ',' '.' ';' ));
            spacing: 8;
            yourself);
        yourself
]



"Migrated from MAUI TextCaseConverterPage.xaml + TextCaseConverterViewModel"
SmalltalkMVUApp subclass: #TextCaseConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

TextCaseConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #input -> '' }
]



TextCaseConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setInput -> [ model at: #input putImmutable: (msg at: #value) ].
        #_ -> [ model ]
    }
]



TextCaseConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 10;
        spacing: 10;
        alignment: #stretch;
        add: (Label new
            text: 'The TextCaseConverter is a converter that allows users to convert the casing of an incoming string type binding. The Type property is used to define what kind of casing will be applied to the string.';
            color: '#888888';
            yourself);
        add: (Label new
            text: 'The Entered Text will be converted to upper case';
            color: '#888888';
            yourself);
        add: (TextField new
            text: ((model at: #input) asString);
            backgroundColor: '#FAFAFA';
            onChange: [ :val |
                dispatch value: #{
                    #type -> #setInput.
                    #value -> val
                }
            ];
            placeholder: 'Enter text here';
            foregroundColor: '#888888';
            yourself);
        add: (Label new
            text: (((model at: #input) asString) asUppercase);
            padding: 7;
            color: '#888888';
            yourself);
        yourself
]



"Migrated from MAUI VariableMultiValueConverterPage.xaml + VariableMultiValueConverterViewModel"
SmalltalkMVUApp subclass: #VariableMultiValueConverterPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

VariableMultiValueConverterPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isAllGroupSwitch1On -> false.
        #isAllGroupSwitch2On -> false.
        #isAnyGroupSwitch1On -> false.
        #isAnyGroupSwitch2On -> false.
        #isGreaterThanGroupSwitch1On -> false.
        #isGreaterThanGroupSwitch2On -> false.
        #isGreaterThanGroupSwitch3On -> false.
        #isGreaterThanGroupSwitch4On -> false
    }
]



VariableMultiValueConverterPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setIsAllGroupSwitch1On -> [ model at: #isAllGroupSwitch1On putImmutable: ((msg at: #value) == true) ].
        #setIsAllGroupSwitch2On -> [ model at: #isAllGroupSwitch2On putImmutable: ((msg at: #value) == true) ].
        #setIsAnyGroupSwitch1On -> [ model at: #isAnyGroupSwitch1On putImmutable: ((msg at: #value) == true) ].
        #setIsAnyGroupSwitch2On -> [ model at: #isAnyGroupSwitch2On putImmutable: ((msg at: #value) == true) ].
        #setIsGreaterThanGroupSwitch1On -> [
            model at: #isGreaterThanGroupSwitch1On putImmutable: ((msg at: #value) == true)
        ].
        #setIsGreaterThanGroupSwitch2On -> [
            model at: #isGreaterThanGroupSwitch2On putImmutable: ((msg at: #value) == true)
        ].
        #setIsGreaterThanGroupSwitch3On -> [
            model at: #isGreaterThanGroupSwitch3On putImmutable: ((msg at: #value) == true)
        ].
        #setIsGreaterThanGroupSwitch4On -> [
            model at: #isGreaterThanGroupSwitch4On putImmutable: ((msg at: #value) == true)
        ].
        #_ -> [ model ]
    }
]



VariableMultiValueConverterPageApp >> isOn: value [
    <protocol: 'mvu-lifecycle'>
    ^ value == true
]



VariableMultiValueConverterPageApp >> flagBox: isOn [
    <protocol: 'ui-views'>
    ^ Card new
        width: 40;
        height: 40;
        cornerRadius: 4;
        backgroundColor: (isOn ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]);
        yourself
]



VariableMultiValueConverterPageApp >> allConditionOn: model [
    "True only when every All-group switch is on."
    <protocol: 'mvu-lifecycle'>
    ^ ((self isOn: (model at: #isAllGroupSwitch1On)) and: [ self isOn: (model at: #isAllGroupSwitch2On) ])
]



VariableMultiValueConverterPageApp >> anyConditionOn: model [
    "True when any Any-group switch is on."
    <protocol: 'mvu-lifecycle'>
    ^ ((self isOn: (model at: #isAnyGroupSwitch1On)) or: [ self isOn: (model at: #isAnyGroupSwitch2On) ])
]



VariableMultiValueConverterPageApp >> greaterThanConditionOn: model [
    "True when more than two GreaterThan-group switches are on (MAUI Count=2 GreaterThan)."
    <protocol: 'mvu-lifecycle'>
    | n1 n2 n3 n4 |
    "Blocks capture a copied env — do not mutate an outer count temp inside ifTrue:."
    n1 := (self isOn: (model at: #isGreaterThanGroupSwitch1On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    n2 := (self isOn: (model at: #isGreaterThanGroupSwitch2On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    n3 := (self isOn: (model at: #isGreaterThanGroupSwitch3On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    n4 := (self isOn: (model at: #isGreaterThanGroupSwitch4On)) ifTrue: [ 1 ] ifFalse: [ 0 ].
    ^ (((n1 + n2) + n3) + n4) > 2
]



VariableMultiValueConverterPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | allOk anyOk gtOk |
    allOk := self allConditionOn: model.
    anyOk := self anyConditionOn: model.
    gtOk := self greaterThanConditionOn: model.
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 8;
            padding: 12;
            add: (Label new
                text: 'The VariableMultiValueConverter is a converter that allows users to convert multiple bool value bindings to a single bool. It does this by enabling them to specify whether All, Any, None or a specific number of values are true as specified in ConditionType. This is useful when combined with MultiBinding.';
                color: '#888888';
                yourself);
            add: (Label new
                text: 'The All Condition Type';
                fontSize: 18;
                color: #black;
                yourself);
            add: (Label new
                text: 'The box and label below will change when all the following switches are set to on.';
                color: '#888888';
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                add: (self flagBox: allOk);
                add: (Label new
                    text: (allOk asString);
                    color: #black;
                    yourself);
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isAllGroupSwitch1On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsAllGroupSwitch1On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isAllGroupSwitch2On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsAllGroupSwitch2On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Label new
                text: 'The Any Condition Type';
                fontSize: 18;
                color: #black;
                yourself);
            add: (Label new
                text: 'The box and label below will change when any of the following switches are set to on.';
                color: '#888888';
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                add: (self flagBox: anyOk);
                add: (Label new
                    text: (anyOk asString);
                    color: #black;
                    yourself);
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isAnyGroupSwitch1On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsAnyGroupSwitch1On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isAnyGroupSwitch2On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsAnyGroupSwitch2On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Label new
                text: 'The Greater Than Condition Type';
                fontSize: 18;
                color: #black;
                yourself);
            add: (Label new
                text: 'The box and label below will change when more than two of the following switches are set to on.';
                color: '#888888';
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                add: (self flagBox: gtOk);
                add: (Label new
                    text: (gtOk asString);
                    color: #black;
                    yourself);
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isGreaterThanGroupSwitch1On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsGreaterThanGroupSwitch1On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isGreaterThanGroupSwitch2On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsGreaterThanGroupSwitch2On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isGreaterThanGroupSwitch3On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsGreaterThanGroupSwitch3On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            add: (Switch new
                isOn: (self isOn: (model at: #isGreaterThanGroupSwitch4On));
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setIsGreaterThanGroupSwitch4On.
                        #value -> (val == true)
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AppThemePage.xaml + AppThemeViewModel"
SmalltalkMVUApp subclass: #AppThemePageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AppThemePageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isDarkTheme -> false.
        #status -> 'Light theme'
    }
]



AppThemePageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #switch_Toggled -> [
            | next dark |
            dark := (msg at: #value) == true.
            next := model at: #isDarkTheme putImmutable: dark.
            next at: #status putImmutable: (dark ifTrue: [ 'Dark theme' ] ifFalse: [ 'Light theme' ])
        ].
        #_ -> [ model ]
    }
]



AppThemePageApp >> view: model dispatch: dispatch [
    "AppThemeColor Light=Green Dark=Red + AppThemeObject images; host resolves AppThemeBinding via userAppTheme:."
    <protocol: 'ui-views'>
    | dark |
    dark := (model at: #isDarkTheme) == true.
    ^ VerticalStack new
        userAppTheme: (dark ifTrue: [ #dark ] ifFalse: [ #light ]);
        spacing: 14;
        backgroundColor: '{AppThemeBinding Light=#FFFFFF, Dark=#212121}';
        add: (Label new
            text: 'AppTheme provides extension methods and markup extensions that make it easy to assign Light Theme, Dark Theme and Default Theme';
            alignment: #center;
            color: '{AppThemeBinding Light=Green, Dark=Red}';
            yourself);
        add: (Label new
            text: 'This color comes from the resource dictionary!';
            alignment: #center;
            fontSize: 20;
            color: '{AppThemeBinding Light=Green, Dark=Red}';
            yourself);
        add: (Label new
            text: 'The below image comes from the resource dictionary!';
            alignment: #center;
            color: '{AppThemeBinding Light=Green, Dark=Red}';
            yourself);
        add: (Image new
            source: '{AppThemeBinding Light=dotnet_bot.png, Dark=avatar_icon.png}';
            width: 100;
            height: 100;
            alignment: #center;
            yourself);
        add: (Label new
            text: 'This color comes from a style!';
            alignment: #center;
            fontSize: 10;
            color: '{AppThemeBinding Light=Green, Dark=Red}';
            yourself);
        add: (HorizontalStack new
            padding: 0;
            spacing: 5;
            alignment: #center;
            add: (Switch new
                isOn: dark;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #switch_Toggled.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: 'Toggle Dark/Light Theme';
                alignment: #center;
                color: '{AppThemeBinding Light=Green, Dark=Red}';
                yourself);
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            alignment: #center;
            color: '{AppThemeBinding Light=Green, Dark=Red}';
            yourself);
        yourself
]



"Migrated from MAUI BadgePage.xaml + BadgeViewModel"
SmalltalkMVUApp subclass: #BadgePageApp
    instanceVariableNames: ''
    classVariableNames: ''.

BadgePageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #badgeCount -> 0.
        #status -> 'Badge count: 0'
    }
]



BadgePageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #increment -> [
            | next n |
            n := ((model at: #badgeCount) == nil) ifTrue: [ 0 ] ifFalse: [ model at: #badgeCount ].
            next := model at: #badgeCount putImmutable: (n + 1).
            next at: #status putImmutable: ('Badge count: ' , ((n + 1) asString))
        ].
        #decrement -> [
            | n next |
            n := ((model at: #badgeCount) == nil) ifTrue: [ 0 ] ifFalse: [ model at: #badgeCount ].
            (n > 0) ifTrue: [
                next := model at: #badgeCount putImmutable: (n - 1).
                next at: #status putImmutable: ('Badge count: ' , ((n - 1) asString))
            ] ifFalse: [ model ]
        ].
        #_ -> [ model ]
    }
]



BadgePageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        add: (Label new
            text: 'Badge allows developers to set the app icon badge number on the homescreen';
            alignment: #center;
            color: #black;
            yourself);
        add: (Label new
            text: 'Toggle the app icon Badge count using the buttons below, then minimize the application to see its Badge count updated on the home screen';
            alignment: #center;
            color: #black;
            yourself);
        add: (HorizontalStack new
            spacing: 12;
            add: (Button new
                text: '+';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #end;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #increment ];
                yourself);
            add: (Button new
                text: '-';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #start;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #decrement ];
                yourself);
            yourself);
        add: (Label new
            text: 'Toggle Home Screen Icon Badge Count';
            alignment: #center;
            fontSize: 18;
            color: #black;
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            alignment: #center;
            fontSize: 20;
            bold;
            color: #black;
            yourself);
        add: (Label new
            text: 'Note: Android requires device-specific implementation to support app icon badge counts. Windows shows the taskbar badge only for a packaged app, and this Sample is built unpackaged. See the .NET MAUI Community Toolkit documentation for more information';
            backgroundColor: 'LightYellow';
            alignment: #center;
            bold;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI FileSaverPage.xaml + FileSaverViewModel"
SmalltalkMVUApp subclass: #FileSaverPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

FileSaverPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #progress -> 0.0.
        #status -> ''.
        #lastSavedPath -> ''.
        #permissionsGranted -> true
    }
]



FileSaverPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #saveFile -> [
            ((model at: #permissionsGranted) == true) ifTrue: [
                ((model at: #status putImmutable: 'File is saved: ~/Documents/test.txt') at: #lastSavedPath putImmutable: '~/Documents/test.txt') at: #progress putImmutable: 1.0
            ] ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
        ].
        #saveFileStatic -> [
            ((model at: #permissionsGranted) == true) ifTrue: [
                ((model at: #status putImmutable: 'File is saved: DCIM/test.txt') at: #lastSavedPath putImmutable: 'DCIM/test.txt') at: #progress putImmutable: 1.0
            ] ifFalse: [ model ]
        ].
        #saveFileInstance -> [
            ((model at: #permissionsGranted) == true) ifTrue: [
                ((model at: #status putImmutable: 'File is saved: ~/Downloads/toolkit.txt') at: #lastSavedPath putImmutable: '~/Downloads/toolkit.txt') at: #progress putImmutable: 1.0
            ] ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
        ].
        #_ -> [ model ]
    }
]



FileSaverPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        add: (Label new
            text: 'FileSaver allows selecting target folder and saving files to the file system';
            alignment: #center;
            color: #black;
            yourself);
        add: (Button new
            text: 'Save using FileSaver from DI Container';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #saveFile ];
            yourself);
        add: (Button new
            text: 'Save using static FileSaver';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #saveFileStatic ];
            yourself);
        add: (Button new
            text: 'Save using new instance of FileSaver';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #saveFileInstance ];
            yourself);
        add: (Card new
            height: 8;
            cornerRadius: 4;
            backgroundColor: '#E0E0E0';
            add: (Card new
                height: 8;
                width: (((model at: #progress) asNumber) * 280);
                cornerRadius: 4;
                backgroundColor: '#1976D2';
                yourself);
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            alignment: #center;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI FolderPickerPage.xaml + FolderPickerViewModel"
SmalltalkMVUApp subclass: #FolderPickerPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

FolderPickerPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #status -> ''.
        #pickedFolder -> ''.
        #permissionsGranted -> true.
        #isAlertOpen -> false.
        #alertTitle -> ''.
        #alertBody -> ''
    }
]



FolderPickerPageApp >> update: msg model: model [
    "Opens a native folder dialog (FolderPicker pickInitial:/pick); success shows an alert Overlay like MAUI DisplayAlert."
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #pickFolder -> [
            ((model at: #permissionsGranted) == true) ifTrue: [
                model withCmd: ((FolderPicker pickInitial: 'userProfile') toCmdKey: #pickFolder onSuccess: [ :folder |
                    #{
                        #type -> #sampleMsg.
                        #msg -> #{
                            #type -> #folderPicked.
                            #folder -> folder.
                            #includeFileCount -> false
                        }
                    }
                ] onError: [ :err |
                    #{
                        #type -> #sampleMsg.
                        #msg -> #{
                            #type -> #folderPickFailed.
                            #error -> err
                        }
                    }
                ])
            ] ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
        ].
        #pickFolderStatic -> [
            ((model at: #permissionsGranted) == true) ifTrue: [
                model withCmd: ((FolderPicker pickInitial: 'DCIM') toCmdKey: #pickFolderStatic onSuccess: [ :folder |
                    #{
                        #type -> #sampleMsg.
                        #msg -> #{
                            #type -> #folderPicked.
                            #folder -> folder.
                            #includeFileCount -> true
                        }
                    }
                ] onError: [ :err |
                    #{
                        #type -> #sampleMsg.
                        #msg -> #{
                            #type -> #folderPickFailed.
                            #error -> err
                        }
                    }
                ])
            ] ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
        ].
        #pickFolderInstance -> [
            ((model at: #permissionsGranted) == true) ifTrue: [
                model withCmd: ((FolderPicker pick) toCmdKey: #pickFolderInstance onSuccess: [ :folder |
                    #{
                        #type -> #sampleMsg.
                        #msg -> #{
                            #type -> #folderPicked.
                            #folder -> folder.
                            #includeFileCount -> false
                        }
                    }
                ] onError: [ :err |
                    #{
                        #type -> #sampleMsg.
                        #msg -> #{
                            #type -> #folderPickFailed.
                            #error -> err
                        }
                    }
                ])
            ] ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
        ].
        #folderPicked -> [
            | folder name path body next count |
            folder := msg at: #folder.
            name := ((folder at: #name) == nil) ifTrue: [ '' ] ifFalse: [ (folder at: #name) asString ].
            path := ((folder at: #path) == nil) ifTrue: [ '' ] ifFalse: [ (folder at: #path) asString ].
            body := (('Name: ' , name) , '
Path: ') , path.
            ((msg at: #includeFileCount) == true) ifTrue: [
                count := FolderPicker countFiles: path.
                body := (body , '
Files count: ') , (count asString)
            ].
            next := model at: #pickedFolder putImmutable: path.
            next := next at: #status putImmutable: ('Folder is picked: ' , path).
            next := next at: #alertTitle putImmutable: 'Folder picked'.
            next := next at: #alertBody putImmutable: body.
            next at: #isAlertOpen putImmutable: true
        ].
        #folderPickFailed -> [
            | next err |
            err := ((msg at: #error) == nil) ifTrue: [ 'Folder is not picked' ] ifFalse: [ (msg at: #error) asString ].
            next := model at: #status putImmutable: ('Folder is not picked, ' , err).
            next := next at: #alertTitle putImmutable: 'Folder is not picked'.
            next := next at: #alertBody putImmutable: err.
            next at: #isAlertOpen putImmutable: true
        ].
        #closeAlert -> [ model at: #isAlertOpen putImmutable: false ].
        #_ -> [ model ]
    }
]



FolderPickerPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body |
    body := VerticalStack new
        spacing: 12;
        padding: 12;
        add: (Label new
            text: 'FolderPicker allows you to pick a folder from the device';
            alignment: #center;
            color: #black;
            yourself);
        add: (Button new
            text: 'Pick Folder using FolderPicker from DI Container';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #pickFolder ];
            yourself);
        add: (Button new
            text: 'Pick Folder using static FolderPicker';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #pickFolderStatic ];
            yourself);
        add: (Button new
            text: 'Pick Folder using new instance of FolderPicker';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            alignment: #center;
            fontSize: 14;
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #pickFolderInstance ];
            yourself);
        yourself.
    ((model at: #isAlertOpen) == true) ifFalse: [ ^ body ].
    ^ Overlay new
        add: body;
        add: (ModalLayer new
            backgroundColor: '#66000000';
            add: (Card new
                padding: 20;
                cornerRadius: 12;
                backgroundColor: '#FFFFFF';
                width: 360;
                add: (VerticalStack new
                    spacing: 12;
                    add: (Label new
                        text: ((model at: #alertTitle) asString);
                        fontSize: 18;
                        bold;
                        color: #black;
                        yourself);
                    add: (Label new
                        text: ((model at: #alertBody) asString);
                        fontSize: 14;
                        color: #black;
                        yourself);
                    add: (Button new
                        text: 'OK';
                        padding: 12;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #closeAlert ];
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI OfflineSpeechToTextPage.xaml + OfflineSpeechToTextViewModel"
SmalltalkMVUApp subclass: #OfflineSpeechToTextPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

OfflineSpeechToTextPageApp >> init [
    ^ #{
        #isWaitingForSpeech -> false.
        #recognitionText -> 'Welcome to .NET MAUI Community Toolkit!'.
        #canStartListenExecute -> true.
        #canStopListenExecute -> false.
        #state -> ''.
        #status -> ''.
        #currentLocale -> 'en-US'.
        #onDeviceRecognition -> true
    }
]



OfflineSpeechToTextPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #startListen -> [
            | next locale onDevice |
            locale := ((model at: #currentLocale) == nil) ifTrue: [ 'en-US' ] ifFalse: [ (model at: #currentLocale) asString ].
            (locale = '') ifTrue: [ locale := 'en-US' ].
            onDevice := (model at: #onDeviceRecognition) == true.
            next := model at: #canStartListenExecute putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: true.
            next := next at: #isWaitingForSpeech putImmutable: true.
            next := next at: #state putImmutable: 'Listening'.
            next := next at: #recognitionText putImmutable: 'Begin speaking…'.
            next := next at: #status putImmutable: 'Listen started'.
            next withCmd: ((SpeechToText startLocale: locale onDevice: onDevice) toCmdKey: #speechListen onSuccess: [ :text |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #speechCompleted.
                        #text -> text
                    }
                }
            ] onError: [ :err |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #speechFailed.
                        #error -> err
                    }
                }
            ])
        ].
        #stopListen -> [
            | next |
            SpeechToText stop.
            next := model at: #status putImmutable: 'Stopping…'.
            next at: #state putImmutable: 'Stopping'
        ].
        #speechPartial -> [
            | next text |
            text := ((msg at: #text) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #text) asString ].
            next := model at: #recognitionText putImmutable: text.
            next := next at: #isWaitingForSpeech putImmutable: false.
            next at: #state putImmutable: 'Listening'
        ].
        #speechCompleted -> [
            | next text |
            text := ((msg at: #text) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #text) asString ].
            (text = '') ifTrue: [ text := 'Welcome to .NET MAUI Community Toolkit!' ].
            next := model at: #recognitionText putImmutable: text.
            next := next at: #isWaitingForSpeech putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: false.
            next := next at: #canStartListenExecute putImmutable: true.
            next := next at: #state putImmutable: 'Idle'.
            next at: #status putImmutable: 'Listen completed'
        ].
        #speechFailed -> [
            | next err |
            err := ((msg at: #error) == nil) ifTrue: [ 'Speech recognition failed' ] ifFalse: [ (msg at: #error) asString ].
            next := model at: #recognitionText putImmutable: err.
            next := next at: #isWaitingForSpeech putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: false.
            next := next at: #canStartListenExecute putImmutable: true.
            next := next at: #state putImmutable: 'Error'.
            next at: #status putImmutable: err
        ].
        #play -> [ model at: #status putImmutable: 'play' ].
        #stopListenWithCanceledToken -> [
            | next |
            next := model at: #isWaitingForSpeech putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: false.
            next := next at: #canStartListenExecute putImmutable: true.
            next := next at: #state putImmutable: 'Stopped (canceled token)'.
            next := next at: #status putImmutable: 'StopListenAsync with a canceled token returned without an exception'.
            next withCmd: (Cmd cancel: #speechListen)
        ].
        #_ -> [ model ]
    }
]



OfflineSpeechToTextPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 30;
            spacing: 20;
            add: (Label new
                text: 'OfflineSpeechToText allows the user to convert speech to text in real time in offline.';
                alignment: #center;
                color: #black;
                yourself);
            add: (Label new
                text: 'State';
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #state) asString);
                alignment: #center;
                fontSize: 18;
                color: #black;
                yourself);
            add: (Label new
                text: 'Language Output';
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #recognitionText) asString);
                alignment: #center;
                fontSize: 18;
                color: #black;
                yourself);
            add: (Card new
                padding: 12;
                add: (VerticalStack new
                    spacing: 12;
                    add: (HorizontalStack new
                        spacing: 12;
                        add: (Button new
                            text: 'StartListenAsync';
                            padding: 14;
                            cornerRadius: 8;
                            backgroundColor: '#1976D2';
                            alignment: #end;
                            fontSize: 14;
                            foregroundColor: '#FFFFFF';
                            onTap: [ dispatch value: #startListen ];
                            yourself);
                        add: (Button new
                            text: 'StopListenAsync';
                            padding: 14;
                            cornerRadius: 8;
                            backgroundColor: '#1976D2';
                            alignment: #start;
                            fontSize: 14;
                            foregroundColor: '#FFFFFF';
                            onTap: [ dispatch value: #stopListen ];
                            yourself);
                        yourself);
                    add: (Label new
                        text: 'The `StartListenAsync` API starts the speech-to-text service and shares the results using `RecognitionResultUpdated` event and `RecognitionResultCompleted` event.';
                        alignment: #center;
                        fontSize: 12;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI SpeechToTextPage.xaml + SpeechToTextViewModel"
SmalltalkMVUApp subclass: #SpeechToTextPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

SpeechToTextPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #locales -> #( 'en-US' 'en-GB' 'de-DE' 'fr-FR' ).
        #isWaitingForSpeech -> false.
        #currentLocale -> 'en-US'.
        #recognitionText -> 'Welcome to .NET MAUI Community Toolkit!'.
        #canStartListenExecute -> true.
        #canStopListenExecute -> false.
        #status -> ''.
        #state -> ''.
        #onDeviceRecognition -> false
    }
]



SpeechToTextPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #setLocales -> [
            | next |
            next := model at: #locales putImmutable: (SpeechToText locales).
            next := next at: #currentLocale putImmutable: 'en-US'.
            next at: #status putImmutable: 'Locales loaded'
        ].
        #play -> [
            | next spoken |
            spoken := (model at: #recognitionText) asString.
            spoken := (spoken = '') ifTrue: [ 'Welcome to .NET MAUI Community Toolkit!' ] ifFalse: [ spoken ].
            next := model at: #status putImmutable: ('Speak: ' , spoken).
            next := next at: #state putImmutable: 'Playing'.
            next withCmd: ((TextToSpeech speak: spoken) toCmdKey: #speak onSuccess: [ :_ |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{ #type -> #speakDone }
                }
            ] onError: [ :err |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #speechFailed.
                        #error -> err
                    }
                }
            ])
        ].
        #speakDone -> [
            | next |
            next := model at: #state putImmutable: 'Idle'.
            next at: #status putImmutable: 'Speak completed'
        ].
        #startListen -> [
            | next locale onDevice |
            locale := ((model at: #currentLocale) == nil) ifTrue: [ 'en-US' ] ifFalse: [ (model at: #currentLocale) asString ].
            (locale = '') ifTrue: [ locale := 'en-US' ].
            onDevice := (model at: #onDeviceRecognition) == true.
            next := model at: #canStartListenExecute putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: true.
            next := next at: #isWaitingForSpeech putImmutable: true.
            next := next at: #state putImmutable: 'Listening'.
            next := next at: #recognitionText putImmutable: 'Begin speaking…'.
            next := next at: #locales putImmutable: (SpeechToText locales).
            next := next at: #status putImmutable: 'Listen started'.
            next withCmd: ((SpeechToText startLocale: locale onDevice: onDevice) toCmdKey: #speechListen onSuccess: [ :text |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #speechCompleted.
                        #text -> text
                    }
                }
            ] onError: [ :err |
                #{
                    #type -> #sampleMsg.
                    #msg -> #{
                        #type -> #speechFailed.
                        #error -> err
                    }
                }
            ])
        ].
        #stopListen -> [
            | next |
            SpeechToText stop.
            next := model at: #status putImmutable: 'Stopping…'.
            next at: #state putImmutable: 'Stopping'
        ].
        #speechPartial -> [
            | next text |
            text := ((msg at: #text) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #text) asString ].
            next := model at: #recognitionText putImmutable: text.
            next := next at: #isWaitingForSpeech putImmutable: false.
            next at: #state putImmutable: 'Listening'
        ].
        #speechCompleted -> [
            | next text |
            text := ((msg at: #text) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #text) asString ].
            (text = '') ifTrue: [ text := 'Welcome to .NET MAUI Community Toolkit!' ].
            next := model at: #recognitionText putImmutable: text.
            next := next at: #isWaitingForSpeech putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: false.
            next := next at: #canStartListenExecute putImmutable: true.
            next := next at: #state putImmutable: 'Idle'.
            next at: #status putImmutable: 'Listen completed'
        ].
        #speechFailed -> [
            | next err |
            err := ((msg at: #error) == nil) ifTrue: [ 'Speech recognition failed' ] ifFalse: [ (msg at: #error) asString ].
            next := model at: #recognitionText putImmutable: err.
            next := next at: #isWaitingForSpeech putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: false.
            next := next at: #canStartListenExecute putImmutable: true.
            next := next at: #state putImmutable: 'Error'.
            next at: #status putImmutable: err
        ].
        #stopListenWithCanceledToken -> [
            | next |
            next := model at: #isWaitingForSpeech putImmutable: false.
            next := next at: #canStopListenExecute putImmutable: false.
            next := next at: #canStartListenExecute putImmutable: true.
            next := next at: #state putImmutable: 'Stopped (canceled token)'.
            next := next at: #status putImmutable: 'StopListenAsync with a canceled token returned without an exception'.
            next withCmd: (Cmd cancel: #speechListen)
        ].
        #_ -> [ model ]
    }
]



SpeechToTextPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 30;
            spacing: 20;
            add: (Label new
                text: 'SpeechToText allows the user to convert speech to text in real time';
                alignment: #center;
                color: #black;
                yourself);
            add: (Label new
                text: 'Locale';
                bold;
                color: #black;
                yourself);
            add: (ListView new
                items: (model at: #locales);
                spacing: 4;
                yourself);
            add: (Label new
                text: 'State';
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #state) asString);
                alignment: #center;
                fontSize: 18;
                color: #black;
                yourself);
            add: (Label new
                text: 'Language Output';
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #recognitionText) asString);
                alignment: #center;
                fontSize: 18;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: '#666666';
                yourself);
            add: (Button new
                text: 'Play';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #center;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #play ];
                yourself);
            add: (Card new
                padding: 12;
                add: (VerticalStack new
                    spacing: 12;
                    add: (HorizontalStack new
                        spacing: 12;
                        add: (Button new
                            text: 'StartListenAsync';
                            padding: 14;
                            cornerRadius: 8;
                            backgroundColor: '#1976D2';
                            alignment: #end;
                            fontSize: 14;
                            foregroundColor: '#FFFFFF';
                            onTap: [ dispatch value: #startListen ];
                            yourself);
                        add: (Button new
                            text: 'StopListenAsync';
                            padding: 14;
                            cornerRadius: 8;
                            backgroundColor: '#1976D2';
                            alignment: #start;
                            fontSize: 14;
                            foregroundColor: '#FFFFFF';
                            onTap: [ dispatch value: #stopListen ];
                            yourself);
                        yourself);
                    add: (Label new
                        text: 'The `StartListenAsync` API starts the speech-to-text service and shares the results using `RecognitionResultUpdated` event and `RecognitionResultCompleted` event.';
                        alignment: #center;
                        fontSize: 12;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (Card new
                padding: 12;
                add: (VerticalStack new
                    spacing: 12;
                    add: (Button new
                        text: 'StopListenAsync with a canceled token';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        alignment: #center;
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        onTap: [ dispatch value: #stopListenWithCanceledToken ];
                        yourself);
                    add: (Label new
                        text: 'While the recognizer listens, `StopListenAsync` is called with a token that is already canceled. Windows ignores the token and releases the recognizer. Android, iOS and Mac Catalyst throw an `OperationCanceledException` before they stop anything, so the recognizer keeps listening.';
                        alignment: #center;
                        fontSize: 12;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI ColorAnimationExtensionsPage.xaml + ColorAnimationExtensionsViewModel"
SmalltalkMVUApp subclass: #ColorAnimationExtensionsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ColorAnimationExtensionsPageApp >> init [
    ^ #{
        #colorNames -> ('' mauiColorNames).
        #selectedColor -> 'DarkGreen'.
        #easingNames -> #(
            'Linear'
            'SinIn'
            'SinOut'
            'CubicIn'
            'CubicOut'
            'BounceIn'
            'BounceOut'
            'SpringIn'
            'SpringOut'
        ).
        #selectedEasing -> 'Linear'.
        #rateMs -> '16'.
        #durationMs -> '1500'.
        #borderBackground -> '#FFFFFF'.
        #labelColor -> '#000000'.
        #descriptionColor -> '#000000'.
        #animTargetHex -> ''.
        #animTargetTextHex -> ''.
        #animMs -> 1500.
        #animRate -> 16.
        #animEasing -> 'Linear'.
        #status -> ''
    }
]



ColorAnimationExtensionsPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    "Wrap so AppShellApp can forward the timed msg into this sample."
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



ColorAnimationExtensionsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        #selectColor -> [ model at: #selectedColor putImmutable: ((msg at: #value) asString) ].
        #selectEasing -> [ model at: #selectedEasing putImmutable: ((msg at: #value) asString) ].
        #setRateMs -> [ model at: #rateMs putImmutable: ((msg at: #value) asString) ].
        #setDurationMs -> [ model at: #durationMs putImmutable: ((msg at: #value) asString) ].
        #animate -> [
            | next metrics name ms rate easing |
            name := (model at: #selectedColor) asString.
            (name = '') ifTrue: [ name := 'DarkGreen' ].
            ms := (model at: #durationMs) asString asInteger.
            (ms < 1) ifTrue: [ ms := 1500 ].
            rate := (model at: #rateMs) asString asInteger.
            (rate < 1) ifTrue: [ rate := 16 ].
            easing := (model at: #selectedEasing) asString.
            (easing = '') ifTrue: [ easing := 'Linear' ].
            metrics := name colorConverterMetrics.
            "Keep current painted colors; host tweens via Cmd animate: using #animTarget* specs."
            next := model at: #rateMs putImmutable: (rate asString).
            next := next at: #durationMs putImmutable: (ms asString).
            next := next at: #animTargetHex putImmutable: (metrics at: #hex).
            next := next at: #animTargetTextHex putImmutable: (metrics at: #colorForTextHex).
            next := next at: #animMs putImmutable: ms.
            next := next at: #animRate putImmutable: rate.
            next := next at: #animEasing putImmutable: easing.
            next := next at: #status putImmutable: (((('Animating… (' , easing) , ', ') , (ms asString)) , 'ms)').
            next withCmd: (Cmd batch: #(
                (Cmd animate: #colorBorder)
                (Cmd animate: #colorDescription)
                (self sampleDelay: ms key: #colorAnim msg: #animateDone)
            ))
        ].
        #animateDone -> [
            | next metrics name hex textHex colors easings nextColor nextEasing |
            name := (model at: #selectedColor) asString.
            (name = '') ifTrue: [ name := 'DarkGreen' ].
            metrics := name colorConverterMetrics.
            hex := ((model at: #animTargetHex) asString = '') ifTrue: [ metrics at: #hex ] ifFalse: [ (model at: #animTargetHex) asString ].
            textHex := ((model at: #animTargetTextHex) asString = '') ifTrue: [ metrics at: #colorForTextHex ] ifFalse: [ (model at: #animTargetTextHex) asString ].
            next := model at: #borderBackground putImmutable: hex.
            next := next at: #labelColor putImmutable: textHex.
            next := next at: #descriptionColor putImmutable: hex.
            next := next at: #animTargetHex putImmutable: ''.
            next := next at: #animTargetTextHex putImmutable: ''.
            next := next at: #status putImmutable: (((((('Animated to ' , name) , ' (') , ((model at: #selectedEasing) asString)) , ', ') , ((model at: #durationMs) asString)) , 'ms)').
            "MAUI SetPickersRandomValue — next Animate must target a different color/easing."
            colors := model at: #colorNames.
            easings := model at: #easingNames.
            nextColor := colors atRandom.
            ((nextColor asString) = name) ifTrue: [ nextColor := colors atRandom ].
            nextEasing := easings atRandom.
            next := next at: #selectedColor putImmutable: (nextColor asString).
            next at: #selectedEasing putImmutable: (nextEasing asString)
        ].
        #_ -> [ model ]
    }
]



ColorAnimationExtensionsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | targetHex targetText ms rate easing borderAnim descAnim |
    targetHex := (model at: #animTargetHex) asString.
    targetText := (model at: #animTargetTextHex) asString.
    ms := model at: #animMs.
    rate := model at: #animRate.
    easing := (model at: #animEasing) asString.
    borderAnim := (targetHex = '') ifTrue: [ nil ] ifFalse: [
        Anim backgroundColorTo: targetHex textColor: targetText ms: ms easing: easing rate: rate
    ].
    descAnim := (targetHex = '') ifTrue: [ nil ] ifFalse: [ Anim textColorTo: targetHex ms: ms easing: easing rate: rate ].
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            add: (Label new
                text: 'The BackgroundColorTo extension method provides an easy way to have an animation to change the BackgroundColor of a VisualElement';
                color: #black;
                yourself);
            add: (Label new
                text: 'The TextColorTo extension method provides an easy way to have an animation to change the TextColor of an element that implements ITextStyle';
                color: (model at: #descriptionColor);
                animationKey: #colorDescription;
                animate: descAnim;
                yourself);
            add: (Label new
                text: 'Color:';
                alignment: #end;
                fontSize: 12;
                color: #black;
                yourself);
            add: (Picker new
                items: (model at: #colorNames);
                selectedItem: (model at: #selectedColor);
                onSelect: [ :item |
                    dispatch value: #{
                        #type -> #selectColor.
                        #value -> (item asString)
                    }
                ];
                yourself);
            add: (Label new
                text: 'Rate (ms):';
                alignment: #end;
                fontSize: 12;
                color: #black;
                yourself);
            add: (TextField new
                text: ((model at: #rateMs) asString);
                backgroundColor: '#FAFAFA';
                foregroundColor: '#000000';
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setRateMs.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: 'Duration (ms):';
                alignment: #end;
                fontSize: 12;
                color: #black;
                yourself);
            add: (TextField new
                text: ((model at: #durationMs) asString);
                backgroundColor: '#FAFAFA';
                foregroundColor: '#000000';
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setDurationMs.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: 'Easing function:';
                alignment: #end;
                fontSize: 12;
                color: #black;
                yourself);
            add: (Picker new
                items: (model at: #easingNames);
                selectedItem: (model at: #selectedEasing);
                onSelect: [ :item |
                    dispatch value: #{
                        #type -> #selectEasing.
                        #value -> (item asString)
                    }
                ];
                yourself);
            add: (Button new
                text: 'Animate';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#006400';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #animate ];
                yourself);
            add: (Card new
                backgroundColor: (model at: #borderBackground);
                borderColor: '#000000';
                padding: 12;
                animationKey: #colorBorder;
                animate: borderAnim;
                add: (Label new
                    text: 'Watch My Background Color Change';
                    alignment: #center;
                    color: (model at: #labelColor);
                    yourself);
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI KeyboardExtensionsPage.xaml + KeyboardExtensionsViewModel"
SmalltalkMVUApp subclass: #KeyboardExtensionsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

KeyboardExtensionsPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #operationResult -> ''.
        #entryText -> ''.
        #isKeyboardShowing -> false.
        #status -> ''
    }
]



KeyboardExtensionsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setEntryText -> [ model at: #entryText putImmutable: (msg at: #value) ].
        #isKeyboardShowing -> [
            ((model at: #isKeyboardShowing) == true) ifTrue: [
                model at: #operationResult putImmutable: 'Soft Input Is Currently Showing'
            ] ifFalse: [
                model at: #operationResult putImmutable: 'Soft Input Is Currently Hidden'
            ]
        ].
        #hideKeyboard -> [
            (model at: #isKeyboardShowing putImmutable: false) at: #operationResult putImmutable: 'Hide Succeeded'
        ].
        #showKeyboard -> [
            (model at: #isKeyboardShowing putImmutable: true) at: #operationResult putImmutable: 'Show Succeeded'
        ].
        #_ -> [ model ]
    }
]



KeyboardExtensionsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            add: (Label new
                text: 'The Keyboard extension method provides an easy way to open and close the SoftInput Keyboard device on platforms that support it.';
                alignment: #center;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #operationResult) asString);
                color: #black;
                yourself);
            add: (TextField new
                text: ((model at: #entryText) asString);
                backgroundColor: '#FAFAFA';
                foregroundColor: '#000000';
                focusKey: #entryToFocus;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setEntryText.
                        #value -> val
                    }
                ];
                yourself);
            add: (Button new
                text: 'Show Keyboard';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #showKeyboard ];
                yourself);
            add: (Button new
                text: 'Hide Keyboard';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #hideKeyboard ];
                yourself);
            add: (Button new
                text: 'Check Keyboard State';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #isKeyboardShowing ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI GravatarImageSourcePage.xaml + GravatarImageSourceViewModel"
SmalltalkMVUApp subclass: #GravatarImageSourcePageApp
    instanceVariableNames: ''
    classVariableNames: ''.

GravatarImageSourcePageApp >> init [
    "Start with empty Email so Default Image visibly switches (Gravatar ignores d= when the email already has an avatar — e.g. dsiegel@avantipoint.com)."
    ^ #{
        #cacheValidityInDays -> 1.
        #defaultGravatarSelected -> 'MysteryPerson'.
        #email -> ''.
        #enableCache -> true.
        #cacheBust -> 0.
        #defaultGravatarItems -> #(
            'MysteryPerson'
            'FileNotFound'
            'Identicon'
            'MonsterId'
            'Retro'
            'Robohash'
            'Wavatar'
            'Blank'
        ).
        #status -> ''
    }
]



GravatarImageSourcePageApp >> gravatarSource: model [
    <protocol: 'ui-views'>
    | src |
    src := (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString)).
    ((model at: #enableCache) == true) ifTrue: [ ^ src ].
    ^ (src , '&nocache=') , ((model at: #cacheBust) asString)
]



GravatarImageSourcePageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setEmail -> [
            | next |
            next := model at: #email putImmutable: (msg at: #value).
            next at: #cacheBust putImmutable: (((model at: #cacheBust) asInteger) + 1)
        ].
        #setEnableCache -> [
            | next |
            next := model at: #enableCache putImmutable: (msg at: #value).
            next at: #cacheBust putImmutable: (((model at: #cacheBust) asInteger) + 1)
        ].
        #selectDefaultGravatar -> [
            | next |
            next := model at: #defaultGravatarSelected putImmutable: ((msg at: #value) asString).
            next at: #cacheBust putImmutable: (((model at: #cacheBust) asInteger) + 1)
        ].
        #setCacheValidityInDays -> [ model at: #cacheValidityInDays putImmutable: ((msg at: #value) asNumber) ].
        #_ -> [ model ]
    }
]



GravatarImageSourcePageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | gravatarSrc |
    gravatarSrc := self gravatarSource: model.
    "Mirror MAUI GravatarImageSourcePage layout (ScrollView + VerticalStack)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (Label new
                text: 'GravatarImageSource allows you to use as an Image source, a users Gravatar registered image via their email address.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'with Image control';
                color: #black;
                yourself);
            add: (Image new
                source: gravatarSrc;
                width: 128;
                height: 128;
                yourself);
            add: (Label new
                text: 'with Button control';
                color: #black;
                yourself);
            add: (Button new
                text: 'Button';
                imageSource: gravatarSrc;
                imageWidth: 56;
                imageHeight: 56;
                padding: 12;
                cornerRadius: 4;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                animateOnTap: (Anim fadePulse);
                yourself);
            add: (Label new
                text: 'with ImageButton control';
                color: #black;
                yourself);
            add: (ImageButton new
                source: gravatarSrc;
                width: 72;
                height: 73;
                yourself);
            add: (Label new
                text: 'with AvatarView Control';
                color: #black;
                yourself);
            add: (AvatarView new
                source: gravatarSrc;
                width: 128;
                height: 128;
                cornerRadius: '32,0,0,32';
                borderWidth: 4;
                borderBrushStart: 'Blue';
                borderBrushEnd: 'Red';
                yourself);
            add: (Label new
                text: 'Email:';
                color: #black;
                yourself);
            add: (TextField new
                text: ((model at: #email) asString);
                placeholder: 'email@example.com';
                backgroundColor: '#FAFAFA';
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setEmail.
                        #value -> val
                    }
                ];
                foregroundColor: '#000000';
                yourself);
            add: (Label new
                text: 'Default Image:';
                color: #black;
                yourself);
            add: (Picker new
                items: (model at: #defaultGravatarItems);
                selectedItem: (model at: #defaultGravatarSelected);
                onSelect: [ :item |
                    dispatch value: #{
                        #type -> #selectDefaultGravatar.
                        #value -> (item asString)
                    }
                ];
                yourself);
            add: (Label new
                text: 'Enable cache:';
                color: #black;
                yourself);
            add: (Switch new
                isOn: (model at: #enableCache);
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setEnableCache.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: (('Cache Validity (in days): ''' , ((model at: #cacheValidityInDays) asString)) , '''');
                color: #black;
                yourself);
            add: (Slider new
                value: ((model at: #cacheValidityInDays) asNumber);
                min: 1;
                max: 365;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setCacheValidityInDays.
                        #value -> val
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI DockLayoutPage.xaml + DockLayoutViewModel"
SmalltalkMVUApp subclass: #DockLayoutPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

DockLayoutPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



DockLayoutPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



"MAUI DockLayout → TalkDSL DockPanel (dock: edges; last child fills)."
DockLayoutPageApp >> dockChip: text [
    <protocol: 'ui-views'>
    ^ Button new
        text: text;
        padding: 10;
        cornerRadius: 8;
        backgroundColor: '#512BD4';
        foregroundColor: '#FFFFFF';
        alignment: #stretch;
        yourself
]



DockLayoutPageApp >> simpleDockDemo [
    <protocol: 'ui-views'>
    ^ Card new
        height: 400;
        padding: 20;
        backgroundColor: '#F5F5F5';
        cornerRadius: 8;
        add: (DockPanel new
            lastChildFill: true;
            horizontalSpacing: 15;
            verticalSpacing: 10;
            add: ((self dockChip: 'Top')
                dock: #top;
                height: 50;
                yourself);
            add: ((self dockChip: 'Bottom')
                dock: #bottom;
                height: 70;
                yourself);
            add: ((self dockChip: 'Left')
                dock: #left;
                width: 80;
                yourself);
            add: ((self dockChip: 'Right')
                dock: #right;
                width: 90;
                yourself);
            add: (self dockChip: 'Center');
            yourself);
        yourself
]



DockLayoutPageApp >> multiTopDockDemo [
    <protocol: 'ui-views'>
    ^ Card new
        height: 400;
        padding: 20;
        backgroundColor: '#F5F5F5';
        cornerRadius: 8;
        add: (DockPanel new
            lastChildFill: true;
            horizontalSpacing: 15;
            verticalSpacing: 10;
            add: ((self dockChip: 'Top1')
                dock: #top;
                height: 50;
                yourself);
            add: ((self dockChip: 'Top2')
                dock: #top;
                height: 50;
                yourself);
            add: ((self dockChip: 'Top3')
                dock: #top;
                height: 50;
                yourself);
            add: ((self dockChip: 'Bottom')
                dock: #bottom;
                height: 70;
                yourself);
            add: ((self dockChip: 'Left')
                dock: #left;
                width: 80;
                yourself);
            add: ((self dockChip: 'Right')
                dock: #right;
                width: 90;
                yourself);
            add: (self dockChip: 'Center');
            yourself);
        yourself
]



DockLayoutPageApp >> multiCenterDockDemo [
    <protocol: 'ui-views'>
    "MAUI stacks undocked center children; last one expands (ShouldExpandLastChild)."
    ^ Card new
        height: 400;
        padding: 20;
        backgroundColor: '#F5F5F5';
        cornerRadius: 8;
        add: (DockPanel new
            lastChildFill: true;
            horizontalSpacing: 15;
            verticalSpacing: 10;
            add: ((self dockChip: 'Top')
                dock: #top;
                height: 50;
                yourself);
            add: ((self dockChip: 'Bottom')
                dock: #bottom;
                height: 70;
                yourself);
            add: ((self dockChip: 'Left')
                dock: #left;
                width: 80;
                yourself);
            add: ((self dockChip: 'Right')
                dock: #right;
                width: 90;
                yourself);
            add: (DockPanel new
                lastChildFill: true;
                verticalSpacing: 10;
                add: ((self dockChip: 'Center1')
                    dock: #top;
                    yourself);
                add: ((self dockChip: 'Center2')
                    dock: #top;
                    yourself);
                add: (self dockChip: 'Center3');
                yourself);
            yourself);
        yourself
]



DockLayoutPageApp >> noExpandDockDemo [
    <protocol: 'ui-views'>
    "ShouldExpandLastChild=false — center keeps intrinsic height but sits under Top (full center width)."
    ^ Card new
        height: 400;
        padding: 20;
        backgroundColor: '#F5F5F5';
        cornerRadius: 8;
        add: (DockPanel new
            lastChildFill: false;
            horizontalSpacing: 15;
            verticalSpacing: 10;
            add: ((self dockChip: 'Top')
                dock: #top;
                height: 50;
                yourself);
            add: ((self dockChip: 'Bottom')
                dock: #bottom;
                height: 70;
                yourself);
            add: ((self dockChip: 'Left')
                dock: #left;
                width: 80;
                yourself);
            add: ((self dockChip: 'Right')
                dock: #right;
                width: 90;
                yourself);
            add: ((self dockChip: 'Center')
                dock: #top;
                height: 50;
                yourself);
            yourself);
        yourself
]



DockLayoutPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 16;
            padding: 12;
            add: (Label new
                text: 'Simple DockLayout';
                bold;
                color: #black;
                yourself);
            add: (self simpleDockDemo);
            add: (Label new
                text: 'DockLayout with multiple items docked at the top';
                bold;
                color: #black;
                yourself);
            add: (self multiTopDockDemo);
            add: (Label new
                text: 'DockLayout with multiple items at the center';
                bold;
                color: #black;
                yourself);
            add: (self multiCenterDockDemo);
            add: (Label new
                text: 'DockLayout where the last child does not fill the remaining space (ShouldExpandLastChild=false)';
                bold;
                color: #black;
                yourself);
            add: (self noExpandDockDemo);
            yourself);
        yourself
]



"Migrated from MAUI StateContainerPage.xaml + StateContainerViewModel"
SmalltalkMVUApp subclass: #StateContainerPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

StateContainerPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #currentState -> ''.
        #gridState -> ''.
        #animationGridState -> ''.
        #animationPhase -> ''.
        #animationKind -> ''.
        #notFoundState -> ''.
        #notFoundStateExceptionMessage -> ''.
        #fullPageState -> ''.
        #canGridStateChange -> true.
        #canCycleStateChange -> true.
        #canFullPageStateChange -> true.
        #canAnimationStateChange -> true.
        #status -> ''
    }
]



StateContainerPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    "AppShell forwards timed msgs through #sampleMsg."
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



StateContainerPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #sampleMsg -> [ self update: (msg at: #msg) model: model ].
        "MAUI CycleStates: Loading → 2s → Success → 2s → Anything → 2s → default."
        #cycleStates -> [
            | next |
            ((model at: #canCycleStateChange) == false) ifTrue: [ ^ model ].
            next := model at: #currentState putImmutable: 'Loading'.
            next := next at: #canCycleStateChange putImmutable: false.
            next := next at: #status putImmutable: 'State: Loading'.
            next withCmd: (self sampleDelay: 2000 key: #cycleStates msg: #cycleStatesAdvance)
        ].
        #cycleStatesAdvance -> [
            | next state |
            state := (model at: #currentState) asString.
            state := state match: #{
                'Loading' -> [ 'Success' ].
                'Success' -> [ 'Anything' ].
                'Anything' -> [ '' ].
                #_ -> [ '' ]
            }.
            next := model at: #currentState putImmutable: state.
            next := next at: #status putImmutable: ('State: ' , ((state = '') ifTrue: [ '(default)' ] ifFalse: [ state ])).
            (state = '') ifTrue: [
                next := next at: #canCycleStateChange putImmutable: true.
                next withCmd: (Cmd cancel: #cycleStates)
            ] ifFalse: [
                next withCmd: (self sampleDelay: 2000 key: #cycleStates msg: #cycleStatesAdvance)
            ]
        ].
        "MAUI GridWithAnimation: fade/scale the color grid (not the blue action button), then swap state."
        #changeStateWithFadeAnimation -> [
            | next |
            ((model at: #canAnimationStateChange) == false) ifTrue: [ ^ model ].
            next := model at: #canAnimationStateChange putImmutable: false.
            next := next at: #animationKind putImmutable: 'fade'.
            next := next at: #animationPhase putImmutable: 'out'.
            next := next at: #status putImmutable: 'Fade animation…'.
            next withCmd: (Cmd batch: #(
                (Cmd animate: #animationGrid)
                (self sampleDelay: 250 key: #animGrid msg: #animationGridAfterOut)
            ))
        ].
        #changeStateWithCustomAnimation -> [
            | next |
            ((model at: #canAnimationStateChange) == false) ifTrue: [ ^ model ].
            next := model at: #canAnimationStateChange putImmutable: false.
            next := next at: #animationKind putImmutable: 'custom'.
            next := next at: #animationPhase putImmutable: 'out'.
            next := next at: #status putImmutable: 'Custom animation…'.
            next withCmd: (Cmd batch: #(
                (Cmd animate: #animationGrid)
                (self sampleDelay: 100 key: #animGrid msg: #animationGridAfterOut)
            ))
        ].
        #animationGridAfterOut -> [
            | next cur label |
            cur := (model at: #animationGridState) asString.
            next := (cur == 'ReplaceGrid') ifTrue: [ model at: #animationGridState putImmutable: '' ] ifFalse: [ model at: #animationGridState putImmutable: 'ReplaceGrid' ].
            next := next at: #animationPhase putImmutable: 'in'.
            label := (((model at: #animationKind) asString) == 'custom') ifTrue: [ 'Custom animation → ' ] ifFalse: [ 'Fade animation → ' ].
            next := next at: #status putImmutable: (label , ((next at: #animationGridState) asString)).
            next withCmd: (Cmd batch: #(
                (Cmd animate: #animationGrid)
                (self sampleDelay: 250 key: #animGrid msg: #animationGridAfterIn)
            ))
        ].
        #animationGridAfterIn -> [
            | next |
            next := model at: #animationPhase putImmutable: ''.
            next := next at: #animationKind putImmutable: ''.
            next at: #canAnimationStateChange putImmutable: true
        ].
        #toggleGridState -> [
            | next cur |
            cur := (model at: #gridState) asString.
            next := (cur == 'ReplaceGrid') ifTrue: [ model at: #gridState putImmutable: '' ] ifFalse: [ model at: #gridState putImmutable: 'ReplaceGrid' ].
            next at: #status putImmutable: ('GridState: ' , ((next at: #gridState) asString))
        ].
        #toggleNotFoundState -> [
            | next cur |
            cur := (model at: #notFoundState) asString.
            cur := (cur == 'NotFound') ifTrue: [ '' ] ifFalse: [ 'NotFound' ].
            next := model at: #notFoundState putImmutable: cur.
            next := next at: #notFoundStateExceptionMessage putImmutable: ((cur == 'NotFound') ifTrue: [ 'StateContainerException: StateKey NotFound was not found' ] ifFalse: [ '' ]).
            next at: #status putImmutable: ('NotFoundState: ' , ((cur == '') ifTrue: [ 'null' ] ifFalse: [ cur ]))
        ].
        #toggleFullPageState -> [
            | cur next |
            cur := model at: #fullPageState.
            next := ((cur asString = 'Loading') or: [ cur == #Loading ]) ifTrue: [ model at: #fullPageState putImmutable: '' ] ifFalse: [ model at: #fullPageState putImmutable: 'Loading' ].
            next at: #status putImmutable: ('FullPageState: ' , ((next at: #fullPageState) asString))
        ].
        #_ -> [ model ]
    }
]



StateContainerPageApp >> colorButtonGrid [
    <protocol: 'ui-views'>
    "MAUI sample 2×3 colored Button grid (default StateContainer content)."
    ^ VerticalStack new
        spacing: 8;
        padding: 24;
        add: (HorizontalStack new
            spacing: 8;
            add: (Button new
                text: 'Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: #red;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                yourself);
            add: (Button new
                text: 'Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: #green;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                yourself);
            add: (Button new
                text: 'Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: #blue;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Button new
                text: 'Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: #purple;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                yourself);
            add: (Button new
                text: 'Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: #yellow;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                yourself);
            add: (Button new
                text: 'Button';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: #orange;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                yourself);
            yourself);
        yourself
]



StateContainerPageApp >> gridOrReplacement: stateKey [
    <protocol: 'ui-views'>
    (((stateKey asString) == 'ReplaceGrid')) ifTrue: [
        ^ Card new
            padding: 20;
            add: (Label new
                text: 'State replacing the Grid content';
                alignment: #center;
                color: #black;
                yourself);
            yourself
    ].
    ^ self colorButtonGrid
]



StateContainerPageApp >> animationGridAnimFor: model [
    <protocol: 'ui-views'>
    "MAUI ChangeStateWithAnimation before/after specs for GridWithAnimation."
    | phase kind |
    phase := (model at: #animationPhase) asString.
    kind := (model at: #animationKind) asString.
    (phase == 'out') ifTrue: [
        ^ (kind == 'custom') ifTrue: [ Anim scaleTo: 0 ms: 100 ] ifFalse: [ Anim fadeTo: 0 ms: 250 ]
    ].
    (phase == 'in') ifTrue: [
        ^ (kind == 'custom') ifTrue: [ Anim scaleTo: 1 from: 0 ms: 250 ] ifFalse: [ Anim fadeTo: 1 from: 0 ms: 250 ]
    ].
    ^ nil
]



StateContainerPageApp >> animationGridView: model [
    <protocol: 'ui-views'>
    "Color button grid / ReplaceGrid card — host pulse target for Cmd animate: #animationGrid."
    ^ (self gridOrReplacement: (model at: #animationGridState))
        animationKey: #animationGrid;
        animate: (self animationGridAnimFor: model);
        yourself
]



StateContainerPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | cycleContent |
    cycleContent := ((model at: #currentState) asString) match: #{
        'Loading' -> [ 'Loading…' ].
        'Success' -> [ 'Success!' ].
        'Anything' -> [ 'Anything state content' ].
        #_ -> [ 'This is the default content.' ]
    }.
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            add: (Label new
                text: 'The StateContainer properties allow any Layout derived element to become state-aware.';
                color: #black;
                yourself);
            add: (Button new
                text: 'Cycle States Without Animation';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #cycleStates ];
                yourself);
            add: (Label new
                text: 'This will show several states at an interval of 2 seconds.';
                color: #black;
                yourself);
            add: (Label new
                text: ('Current State: ' , ((model at: #currentState) asString));
                alignment: #center;
                fontSize: 8;
                color: #black;
                yourself);
            add: (VerticalStack new
                padding: 24;
                spacing: 0;
                add: (Card new
                    padding: 20;
                    add: (Label new
                        text: cycleContent;
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (Button new
                text: 'Toggle State in Grid Without Animation';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #toggleGridState ];
                yourself);
            add: (Label new
                text: 'A state inside a Grid spans its rows and columns.';
                color: #black;
                yourself);
            add: (self gridOrReplacement: (model at: #gridState));
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            add: (Button new
                text: 'Change State with default fade animation';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                enabled: (model at: #canAnimationStateChange);
                onTap: [ dispatch value: #changeStateWithFadeAnimation ];
                yourself);
            add: (Button new
                text: 'Change State with custom animation';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                enabled: (model at: #canAnimationStateChange);
                onTap: [ dispatch value: #changeStateWithCustomAnimation ];
                yourself);
            add: (self animationGridView: model);
            add: (Button new
                text: 'Change to Nonexistent State';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #toggleNotFoundState ];
                yourself);
            add: (Label new
                text: 'Warning: A StateContainerException is thrown when a StateKey is not found';
                color: #red;
                yourself);
            add: (Label new
                text: ((model at: #notFoundStateExceptionMessage) asString);
                color: #red;
                yourself);
            add: (VerticalStack new
                spacing: 0;
                add: (Card new
                    padding: 20;
                    add: (Label new
                        text: 'This is the default content.';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI UniformItemsLayoutPage.xaml + UniformItemsLayoutViewModel"
SmalltalkMVUApp subclass: #UniformItemsLayoutPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

UniformItemsLayoutPageApp >> init [
    ^ #{
        #items -> #( ).
        #colorBoxes -> #( '#FF0000' '#008000' '#0000FF' '#FFFF00' ).
        #status -> ''
    }
]



UniformItemsLayoutPageApp >> colorChip: hex [
    <protocol: 'ui-views'>
    ^ Card new
        height: 40;
        cornerRadius: 4;
        backgroundColor: hex;
        yourself
]



UniformItemsLayoutPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #addItem -> [
            model at: #items putImmutable: ((model at: #items) addImmutable: (('rnd' , ((((model at: #items) size) + 1) asString)) , '.tmp'))
        ].
        #clearItem -> [ model at: #items putImmutable: #( ) ].
        #handleAddButtonClicked -> [
            | next |
            next := model at: #colorBoxes putImmutable: ((model at: #colorBoxes) addImmutable: '#FFA500').
            next at: #status putImmutable: ('Color boxes: ' , (((next at: #colorBoxes) size) asString))
        ].
        #_ -> [ model ]
    }
]



UniformItemsLayoutPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        padding: 0;
        add: (VerticalStack new
            spacing: 12;
            add: (Label new
                text: 'The UniformItemsLayout creates a grid where each Row and Column will have the same size';
                padding: 0;
                color: #black;
                yourself);
            add: (Button new
                text: 'Add Color Box To Grids';
                padding: 8;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #center;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #handleAddButtonClicked ];
                yourself);
            add: (Label new
                text: 'UniformItemsLayout with default settings';
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (self colorChip: '#FF0000');
                add: (self colorChip: '#008000');
                add: (self colorChip: '#0000FF');
                add: (self colorChip: '#FFFF00');
                yourself);
            add: (Label new
                text: ('Extra color boxes: ' , (((model at: #colorBoxes) size) asString));
                color: #black;
                yourself);
            add: (ListView new
                items: (model at: #colorBoxes);
                spacing: 4;
                yourself);
            add: (Label new
                text: 'UniformItemsLayout with MaxColumns=1';
                color: #black;
                yourself);
            add: (VerticalStack new
                spacing: 8;
                add: (self colorChip: '#FF0000');
                add: (self colorChip: '#008000');
                add: (self colorChip: '#0000FF');
                add: (self colorChip: '#FFFF00');
                yourself);
            add: (Button new
                text: 'Add Random item';
                padding: 8;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #center;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #addItem ];
                yourself);
            add: (Button new
                text: 'Clear items';
                padding: 8;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                alignment: #center;
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                onTap: [ dispatch value: #clearItem ];
                yourself);
            add: (ListView new
                items: (model at: #items);
                spacing: 4;
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI NavigationBarPage.xaml + NavigationBarAndroidViewModel"
SmalltalkMVUApp subclass: #NavigationBarPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

NavigationBarPageApp >> init [
    ^ #{
        #redSliderValue -> 0.
        #greenSliderValue -> 0.
        #blueSliderValue -> 0.
        #navigationBarStyle -> 'Default'.
        #status -> ''
    }
]



NavigationBarPageApp >> hexByte: n [
    <protocol: 'ui-views'>
    | v hi lo digits |
    v := n asNumber asInteger.
    (v < 0) ifTrue: [ v := 0 ].
    (v > 255) ifTrue: [ v := 255 ].
    digits := #(
        '0'
        '1'
        '2'
        '3'
        '4'
        '5'
        '6'
        '7'
        '8'
        '9'
        'A'
        'B'
        'C'
        'D'
        'E'
        'F'
    ).
    hi := (v / 16) asInteger.
    lo := v - (hi * 16).
    ^ (digits at: (hi + 1)) , (digits at: (lo + 1))
]



NavigationBarPageApp >> hexColorFromModel: model [
    <protocol: 'ui-views'>
    ^ (('#' , (self hexByte: (model at: #redSliderValue))) , (self hexByte: (model at: #greenSliderValue))) , (self hexByte: (model at: #blueSliderValue))
]



NavigationBarPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setRed -> [
            | next |
            next := model at: #redSliderValue putImmutable: ((msg at: #value) asNumber asInteger).
            next at: #status putImmutable: ('RGB ' , (self hexColorFromModel: next))
        ].
        #setGreen -> [
            | next |
            next := model at: #greenSliderValue putImmutable: ((msg at: #value) asNumber asInteger).
            next at: #status putImmutable: ('RGB ' , (self hexColorFromModel: next))
        ].
        #setBlue -> [
            | next |
            next := model at: #blueSliderValue putImmutable: ((msg at: #value) asNumber asInteger).
            next at: #status putImmutable: ('RGB ' , (self hexColorFromModel: next))
        ].
        #setStyle -> [
            | next style |
            style := (msg at: #value) asString.
            next := model at: #navigationBarStyle putImmutable: style.
            next at: #status putImmutable: ('Style: ' , style)
        ].
        #_ -> [ model ]
    }
]



NavigationBarPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | barColor style |
    barColor := self hexColorFromModel: model.
    style := (model at: #navigationBarStyle) asString.
    ^ ScrollView new
        add: (VerticalStack new
            padding: 15;
            spacing: 16;
            add: (Label new
                text: 'Slide to change NavigationBar color';
                color: #black;
                yourself);
            add: (Card new
                height: 48;
                cornerRadius: 8;
                backgroundColor: barColor;
                add: (Label new
                    text: ('Preview ' , barColor);
                    alignment: #center;
                    color: '#FFFFFF';
                    yourself);
                yourself);
            add: (Label new
                text: ('Red: ' , ((model at: #redSliderValue) asString));
                color: #black;
                yourself);
            add: (Slider new
                value: (model at: #redSliderValue);
                minimum: 0;
                maximum: 255;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setRed.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: ('Green: ' , ((model at: #greenSliderValue) asString));
                color: #black;
                yourself);
            add: (Slider new
                value: (model at: #greenSliderValue);
                minimum: 0;
                maximum: 255;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setGreen.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: ('Blue: ' , ((model at: #blueSliderValue) asString));
                color: #black;
                yourself);
            add: (Slider new
                value: (model at: #blueSliderValue);
                minimum: 0;
                maximum: 255;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setBlue.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: 'Select NavigationBar style';
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: 'Default';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((style = 'Default') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #setStyle.
                            #value -> 'Default'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Light Content';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((style = 'LightContent') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #setStyle.
                            #value -> 'LightContent'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Dark Content';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((style = 'DarkContent') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #setStyle.
                            #value -> 'DarkContent'
                        }
                    ];
                    yourself);
                yourself);
            add: (Label new
                text: ('Current style: ' , style);
                color: #black;
                yourself);
            add: (Label new
                text: 'DarkContent shows dark navigation buttons, Default and LightContent light ones. With gesture navigation, Android may tint the gesture handle to contrast with what is behind it, whatever the style.';
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewBindablePropertiesPage.xaml + AvatarViewBindablePropertiesViewModel"
SmalltalkMVUApp subclass: #AvatarViewBindablePropertiesPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewBindablePropertiesPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    "Mirror CommunityToolkit AvatarViewBindablePropertiesViewModel.AvatarList."
    ^ #{
        #avatarList -> #(
            #{
                #description -> 'Sam Worthington'.
                #text -> 'SW'.
                #textColor -> 'Blue'.
                #backgroundColor -> 'Yellow'.
                #source -> 'https://aka.ms/campus.jpg'.
                #borderWidth -> 4.
                #padding -> 5.
                #width -> 64.
                #height -> 64.
                #fontSize -> 18.
                #cornerRadius -> 32.
                #borderColor -> 'Red'.
                #bold -> true.
                #italic -> true
            }
            #{
                #description -> 'Zoe Saldana'.
                #text -> 'ZS'.
                #textColor -> 'Yellow'.
                #backgroundColor -> 'Blue'.
                #source -> 'avatar_icon.png'.
                #borderWidth -> 2.
                #padding -> 10.
                #width -> 64.
                #height -> 64.
                #fontSize -> 16.
                #cornerRadius -> 32.
                #borderColor -> 'Yellow'.
                #bold -> true.
                #italic -> false
            }
            #{
                #description -> 'Sigourney Weaver'.
                #text -> 'SW'.
                #textColor -> 'Yellow'.
                #backgroundColor -> 'Green'.
                #source -> ''.
                #borderWidth -> 3.
                #padding -> 5.
                #width -> 48.
                #height -> 64.
                #fontSize -> 14.
                #cornerRadius -> '16,16,0,0'.
                #borderColor -> 'Pink'.
                #bold -> true.
                #italic -> false
            }
            #{
                #description -> 'Stephen Lang'.
                #text -> 'SL'.
                #textColor -> 'White'.
                #backgroundColor -> 'Black'.
                #source -> ''.
                #borderWidth -> 0.
                #padding -> 0.
                #width -> 64.
                #height -> 48.
                #fontSize -> 14.
                #cornerRadius -> '0,0,16,16'.
                #borderColor -> 'Red'.
                #bold -> false.
                #italic -> true
            }
            #{
                #description -> 'Michelle Rodriguez'.
                #text -> 'Michelle Rodriguez'.
                #textColor -> 'Yellow'.
                #backgroundColor -> 'Gray'.
                #source -> ''.
                #borderWidth -> 1.
                #padding -> 1.
                #width -> 128.
                #height -> 72.
                #fontSize -> 14.
                #cornerRadius -> '16,0,16,0'.
                #borderColor -> 'Orange'.
                #bold -> false.
                #italic -> true
            }
        )
    }
]



AvatarViewBindablePropertiesPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewBindablePropertiesPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Static AvatarList from AvatarViewBindablePropertiesViewModel (CollectionView ItemTemplate)."
    ^ VerticalStack new
        spacing: 12;
        alignment: #center;
        add: (Label new
            text: 'AvatarView supports data binding.';
            padding: 4;
            alignment: #center;
            color: '#1C1C1E';
            yourself);
        add: (Spacer new
            height: 1;
            yourself);
        add: (VerticalStack new
            spacing: 8;
            padding: 4;
            width: 200;
            alignment: #center;
            add: (AvatarView new
                text: 'SW';
                textColor: 'Blue';
                backgroundColor: 'Yellow';
                source: 'https://aka.ms/campus.jpg';
                borderWidth: 4;
                padding: 5;
                width: 64;
                height: 64;
                fontSize: 18;
                cornerRadius: 32;
                borderColor: 'Red';
                bold: true;
                italic: true;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'Yellow';
                backgroundColor: 'Blue';
                source: 'avatar_icon.png';
                borderWidth: 2;
                padding: 10;
                width: 64;
                height: 64;
                fontSize: 16;
                cornerRadius: 32;
                borderColor: 'Yellow';
                bold: true;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'SW';
                textColor: 'Yellow';
                backgroundColor: 'Green';
                borderWidth: 3;
                padding: 5;
                width: 48;
                height: 64;
                fontSize: 14;
                cornerRadius: '16,16,0,0';
                borderColor: 'Pink';
                bold: true;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'SL';
                textColor: 'White';
                backgroundColor: 'Black';
                borderWidth: 0;
                padding: 0;
                width: 64;
                height: 48;
                fontSize: 14;
                cornerRadius: '0,0,16,16';
                borderColor: 'Red';
                italic: true;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'Michelle Rodriguez';
                textColor: 'Yellow';
                backgroundColor: 'Gray';
                borderWidth: 1;
                padding: 1;
                width: 128;
                height: 72;
                fontSize: 14;
                cornerRadius: '16,0,16,0';
                borderColor: 'Orange';
                italic: true;
                alignment: #center;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewBordersPage.xaml + AvatarViewBordersViewModel"
SmalltalkMVUApp subclass: #AvatarViewBordersPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewBordersPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewBordersPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewBordersPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewBordersPage.xaml styles (ZS on black, border variants)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView supports all border properties.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderWidth: 0;
                width: 64;
                height: 64;
                cornerRadius: 32;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderWidth: 1;
                borderColor: 'Red';
                width: 64;
                height: 64;
                cornerRadius: 32;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderWidth: 5;
                borderColor: 'Green';
                width: 64;
                height: 64;
                cornerRadius: 32;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderWidth: 3;
                borderBrushStart: 'Blue';
                borderBrushEnd: 'Red';
                width: 64;
                height: 64;
                cornerRadius: 32;
                alignment: #center;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewColorsPage.xaml + AvatarViewColorsViewModel"
SmalltalkMVUApp subclass: #AvatarViewColorsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewColorsPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewColorsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewColorsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewColorsPage.xaml (ZS + colour / gradient fills)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView supports all colour properties for border, background and text.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'Green';
                backgroundColor: 'Red';
                borderColor: 'Yellow';
                borderWidth: 1;
                width: 48;
                height: 48;
                cornerRadius: 24;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'Blue';
                backgroundColor: 'Green';
                borderColor: 'Red';
                borderWidth: 1;
                width: 48;
                height: 48;
                cornerRadius: 24;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'Yellow';
                backgroundColor: 'Blue';
                borderColor: 'Black';
                borderWidth: 1;
                width: 48;
                height: 48;
                cornerRadius: 24;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'Black';
                backgroundBrushStart: 'Gold';
                backgroundBrushEnd: 'Red';
                borderColor: 'Yellow';
                borderWidth: 1;
                width: 48;
                height: 48;
                cornerRadius: 24;
                alignment: #center;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewDayOfWeekPage.xaml + AvatarViewDayOfWeekViewModel"
SmalltalkMVUApp subclass: #AvatarViewDayOfWeekPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewDayOfWeekPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewDayOfWeekPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewDayOfWeekPageApp >> dayAvatar: initials color: color [
    <protocol: 'ui-views'>
    "DayOfWeekDay style: 48×48, CornerRadius 12, black border, black text."
    ^ AvatarView new
        text: initials;
        textColor: 'Black';
        backgroundColor: color;
        borderColor: 'Black';
        borderWidth: 1;
        fontSize: 14;
        width: 48;
        height: 48;
        cornerRadius: 12;
        alignment: #center;
        yourself
]



AvatarViewDayOfWeekPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewDayOfWeekPage.xaml (vertical stack, MON…SUN)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView sample as a Day of the Week.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (self dayAvatar: 'MON' color: '#ABDEE6');
            add: (self dayAvatar: 'TUE' color: '#CBAACB');
            add: (self dayAvatar: 'WED' color: '#FFFF85');
            add: (self dayAvatar: 'THU' color: '#FFCC86');
            add: (self dayAvatar: 'FRI' color: '#F3B0C3');
            add: (self dayAvatar: 'SAT' color: '#CCE2CB');
            add: (self dayAvatar: 'SUN' color: '#97C1A9');
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewGesturesPage.xaml + AvatarViewGesturesViewModel"
SmalltalkMVUApp subclass: #AvatarViewGesturesPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewGesturesPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #status -> '' }
]



AvatarViewGesturesPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #gesture_DragGestureRecognizer -> [ model at: #status putImmutable: 'Drag' ].
        #gesture_PinchGestureRecognizer -> [ model at: #status putImmutable: 'Pinch' ].
        #gesture_PanGestureRecognizer -> [ model at: #status putImmutable: 'Pan' ].
        #gesture_SwipeGestureRecognizer -> [ model at: #status putImmutable: 'Swipe' ].
        #tapped -> [
            model at: #status putImmutable: ('Tapped ' , ((msg at: #value) asString))
        ].
        #_ -> [ model ]
    }
]



AvatarViewGesturesPageApp >> gestureAvatar: label color: color dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Card new
        width: 64;
        height: 64;
        cornerRadius: 32;
        borderColor: '#FFFFFF';
        backgroundColor: color;
        padding: 8;
        onTap: [
            dispatch value: #{
                #type -> #tapped.
                #value -> label
            }
        ];
        add: (Label new
            text: label;
            alignment: #center;
            fontSize: 12;
            bold;
            color: '#FFFFFF';
            yourself);
        yourself
]



AvatarViewGesturesPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        add: (Label new
            text: 'AvatarView supports gestures.';
            padding: 4;
            alignment: #center;
            color: '#1C1C1E';
            yourself);
        add: (Label new
            text: 'Tap an avatar to simulate a gesture.';
            alignment: #center;
            color: '#1C1C1E';
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            alignment: #center;
            add: (self gestureAvatar: 'Tap' color: '#1976D2' dispatch: dispatch);
            add: (self gestureAvatar: 'Drag' color: '#388E3C' dispatch: dispatch);
            add: (self gestureAvatar: 'Pinch' color: '#7B1FA2' dispatch: dispatch);
            add: (self gestureAvatar: 'Pan' color: '#F57C00' dispatch: dispatch);
            add: (self gestureAvatar: 'Swipe' color: '#C62828' dispatch: dispatch);
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            alignment: #center;
            fontSize: 16;
            bold;
            color: '#1C1C1E';
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewImagesPage.xaml + AvatarViewImagesViewModel"
SmalltalkMVUApp subclass: #AvatarViewImagesPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewImagesPageApp >> init [
    ^ #{
        #status -> ''.
        #delayedSource -> ''
    }
]



AvatarViewImagesPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setImageSourceButtonClicked -> [
            (model at: #delayedSource putImmutable: 'avatar_icon.png') at: #status putImmutable: 'Image Source'
        ].
        #_ -> [ model ]
    }
]



AvatarViewImagesPageApp >> badge: text color: color [
    <protocol: 'ui-views'>
    ^ Card new
        padding: 2;
        width: 16;
        height: 16;
        cornerRadius: 8;
        backgroundColor: color;
        alignment: #end;
        verticalAlignment: #top;
        add: (Label new
            text: text;
            alignment: #center;
            fontSize: 11;
            color: #white;
            yourself);
        yourself
]



AvatarViewImagesPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | delayedSrc |
    "Mirror CommunityToolkit AvatarViewImagesPage.xaml (local + URL images, corner badges)."
    delayedSrc := model at: #delayedSource.
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView can use local or URL image sources.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                alignment: #center;
                add: (Button new
                    text: 'Set Image Source';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #setImageSourceButtonClicked ];
                    yourself);
                add: (AvatarView new
                    text: 'AV';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Red';
                    borderWidth: 1;
                    source: delayedSrc;
                    width: 32;
                    height: 32;
                    cornerRadius: 16;
                    fontSize: 10;
                    yourself);
                yourself);
            add: (Overlay new
                width: 40;
                height: 32;
                add: (AvatarView new
                    text: 'ZS';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Black';
                    borderWidth: 1;
                    source: 'avatar_icon.png';
                    width: 32;
                    height: 32;
                    cornerRadius: 16;
                    fontSize: 8;
                    yourself);
                add: (self badge: '8' color: 'Red');
                yourself);
            add: (Overlay new
                width: 72;
                height: 32;
                add: (AvatarView new
                    text: 'ZS';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Black';
                    borderWidth: 1;
                    source: 'https://aka.ms/campus.jpg';
                    width: 32;
                    height: 32;
                    cornerRadius: 16;
                    fontSize: 8;
                    yourself);
                add: (Card new
                    padding: 4;
                    cornerRadius: 8;
                    backgroundColor: 'Green';
                    alignment: #end;
                    verticalAlignment: #top;
                    add: (Label new
                        text: '1200k';
                        alignment: #center;
                        fontSize: 11;
                        color: #white;
                        yourself);
                    yourself);
                yourself);
            add: (Overlay new
                width: 48;
                height: 48;
                add: (AvatarView new
                    text: 'ZS';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Black';
                    borderWidth: 1;
                    source: 'avatar_icon.png';
                    width: 48;
                    height: 48;
                    cornerRadius: 24;
                    yourself);
                add: (Image new
                    source: 'dotnet_bot.png';
                    width: 24;
                    height: 24;
                    alignment: #end;
                    verticalAlignment: #top;
                    yourself);
                yourself);
            add: (Overlay new
                width: 48;
                height: 48;
                add: (AvatarView new
                    text: 'ZS';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Black';
                    borderWidth: 1;
                    source: 'https://aka.ms/campus.jpg';
                    width: 48;
                    height: 48;
                    cornerRadius: 24;
                    yourself);
                add: (Label new
                    text: '♥';
                    fontSize: 18;
                    color: 'Red';
                    alignment: #start;
                    verticalAlignment: #top;
                    yourself);
                yourself);
            add: (Overlay new
                width: 62;
                height: 62;
                add: (AvatarView new
                    text: 'ZS';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Black';
                    borderWidth: 1;
                    source: 'avatar_icon.png';
                    width: 62;
                    height: 62;
                    cornerRadius: 32;
                    fontSize: 24;
                    yourself);
                add: (Label new
                    text: '▦';
                    fontSize: 16;
                    color: 'Black';
                    alignment: #end;
                    verticalAlignment: #bottom;
                    yourself);
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'Black';
                borderWidth: 1;
                source: 'https://aka.ms/campus.jpg';
                width: 62;
                height: 62;
                cornerRadius: 32;
                fontSize: 24;
                alignment: #center;
                yourself);
            add: (Overlay new
                width: 62;
                height: 62;
                add: (AvatarView new
                    text: 'ZS';
                    textColor: 'White';
                    backgroundColor: 'Black';
                    borderColor: 'Blue';
                    borderWidth: 3;
                    padding: 10;
                    source: 'avatar_icon.png';
                    width: 62;
                    height: 62;
                    cornerRadius: 32;
                    fontSize: 24;
                    yourself);
                add: (Label new
                    text: '▦';
                    fontSize: 16;
                    color: 'Black';
                    alignment: #end;
                    verticalAlignment: #bottom;
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewKeyboardPage.xaml + AvatarViewKeyboardViewModel"
SmalltalkMVUApp subclass: #AvatarViewKeyboardPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewKeyboardPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewKeyboardPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewKeyboardPageApp >> key: text bg: bg [
    <protocol: 'ui-views'>
    "MAUI KeyboardKey: 48x32, CornerRadius 24, white stroke/text on red keypad."
    ^ AvatarView new
        text: text;
        textColor: 'White';
        backgroundColor: bg;
        borderColor: 'White';
        borderWidth: 1;
        width: 48;
        height: 32;
        cornerRadius: 24;
        fontSize: 14;
        yourself
]



AvatarViewKeyboardPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | num char |
    "Mirror CommunityToolkit AvatarViewKeyboardPage.xaml SampleKeyboard Grid (Red panel)."
    num := '#80AA0000'.
    char := '#30AA0000'.
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView sample as a Keyboard.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (Card new
                padding: 4;
                spacing: 4;
                cornerRadius: 0;
                borderThickness: 0;
                borderColor: 'Transparent';
                backgroundColor: 'Red';
                alignment: #center;
                add: (HorizontalStack new
                    spacing: 4;
                    add: (self key: '1' bg: num);
                    add: (self key: '2' bg: num);
                    add: (self key: '3' bg: num);
                    yourself);
                add: (HorizontalStack new
                    spacing: 4;
                    add: (self key: '4' bg: num);
                    add: (self key: '5' bg: num);
                    add: (self key: '6' bg: num);
                    yourself);
                add: (HorizontalStack new
                    spacing: 4;
                    add: (self key: '7' bg: num);
                    add: (self key: '8' bg: num);
                    add: (self key: '9' bg: num);
                    yourself);
                add: (HorizontalStack new
                    spacing: 4;
                    add: (self key: ',' bg: char);
                    add: (self key: '0' bg: num);
                    add: (self key: '.' bg: char);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewRatingPage.xaml + AvatarViewRatingViewModel"
SmalltalkMVUApp subclass: #AvatarViewRatingPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewRatingPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewRatingPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewRatingPageApp >> starPolyline [
    <protocol: 'ui-views'>
    "MAUI StrokeShape Polyline for a 48x48 star."
    ^ 'Polyline 24,0 29,16 48,18 34,30 38,48 24,37 10,48 14,30 0,18 19,16'
]



AvatarViewRatingPageApp >> ratingStar: text [
    <protocol: 'ui-views'>
    ^ AvatarView new
        text: text;
        textColor: 'Black';
        backgroundBrushStart: 'Gold';
        backgroundBrushEnd: 'Red';
        borderColor: 'Silver';
        borderWidth: 1;
        fontSize: 14;
        width: 48;
        height: 48;
        strokeShape: (self starPolyline);
        yourself
]



AvatarViewRatingPageApp >> ratingStar: text source: src [
    <protocol: 'ui-views'>
    ^ AvatarView new
        text: text;
        textColor: 'Black';
        backgroundBrushStart: 'Gold';
        backgroundBrushEnd: 'Red';
        borderColor: 'Silver';
        borderWidth: 1;
        fontSize: 14;
        width: 48;
        height: 48;
        strokeShape: (self starPolyline);
        source: src;
        yourself
]



AvatarViewRatingPageApp >> ratingStarHalf: text [
    <protocol: 'ui-views'>
    ^ AvatarView new
        text: text;
        textColor: 'Black';
        backgroundBrushStart: 'Gold';
        backgroundBrushEnd: 'Red';
        borderColor: 'Silver';
        borderWidth: 1;
        fontSize: 14;
        width: 48;
        height: 48;
        strokeShape: (self starPolyline);
        clipWidth: 24;
        yourself
]



AvatarViewRatingPageApp >> ratingStarHalf: text source: src [
    <protocol: 'ui-views'>
    ^ AvatarView new
        text: text;
        textColor: 'Black';
        backgroundBrushStart: 'Gold';
        backgroundBrushEnd: 'Red';
        borderColor: 'Silver';
        borderWidth: 1;
        fontSize: 14;
        width: 48;
        height: 48;
        strokeShape: (self starPolyline);
        source: src;
        clipWidth: 24;
        yourself
]



AvatarViewRatingPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewRatingPage.xaml (star StrokeShape + image row)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView sample as a Ratings.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (HorizontalStack new
                spacing: 4;
                alignment: #center;
                add: (self ratingStar: '1');
                add: (self ratingStar: '2');
                add: (self ratingStar: '3');
                add: (self ratingStar: '4');
                add: (self ratingStarHalf: '5');
                yourself);
            add: (HorizontalStack new
                spacing: 4;
                alignment: #center;
                add: (self ratingStar: '1' source: 'avatar_icon.png');
                add: (self ratingStar: '2' source: 'https://aka.ms/campus.jpg');
                add: (self ratingStarHalf: '3' source: 'avatar_icon.png');
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewShadowsPage.xaml + AvatarViewShadowsViewModel"
SmalltalkMVUApp subclass: #AvatarViewShadowsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewShadowsPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewShadowsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewShadowsPageApp >> shadowed: w h: h corners: corners color: color [
    <protocol: 'ui-views'>
    "MAUI AvatarViewShadows* styles: ZS text, black fill, white stroke, colored drop shadow."
    ^ AvatarView new
        text: 'ZS';
        textColor: 'White';
        backgroundColor: 'Black';
        borderColor: 'White';
        borderWidth: 1;
        width: w;
        height: h;
        cornerRadius: corners;
        shadowColor: color;
        shadowOpacity: 0.5;
        shadowRadius: 10;
        shadowOffset: '10,10';
        alignment: #center;
        yourself
]



AvatarViewShadowsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewShadowsPage.xaml (colored shadows + rotated pointer)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView supports the Shadow property.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (self shadowed: 48 h: 48 corners: 32 color: 'Red');
            add: (self shadowed: 48 h: 48 corners: 16 color: 'Green');
            add: (self shadowed: 32 h: 48 corners: 32 color: 'Blue');
            add: (self shadowed: 48 h: 48 corners: '32,32,32,0' color: 'Brown');
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'White';
                borderWidth: 1;
                width: 48;
                height: 48;
                cornerRadius: '32,32,32,0';
                shadowColor: 'Teal';
                shadowOpacity: 0.5;
                shadowRadius: 10;
                shadowOffset: '10,10';
                rotation: 45;
                alignment: #center;
                yourself);
            add: (Spacer new
                height: 36;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewShapesPage.xaml + AvatarViewShapesViewModel"
SmalltalkMVUApp subclass: #AvatarViewShapesPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewShapesPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewShapesPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewShapesPageApp >> shape: w h: h corners: corners [
    <protocol: 'ui-views'>
    ^ AvatarView new
        text: 'ZS';
        textColor: 'White';
        backgroundColor: 'Black';
        borderColor: 'White';
        borderWidth: 1;
        width: w;
        height: h;
        cornerRadius: corners;
        alignment: #center;
        yourself
]



AvatarViewShapesPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewShapesPage.xaml (CornerRadius shapes)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView supports the .NET MAUI CornerRadius property to modify its shape.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (self shape: 48 h: 48 corners: 24);
            add: (self shape: 48 h: 48 corners: 12);
            add: (self shape: 32 h: 48 corners: 24);
            add: (self shape: 48 h: 32 corners: 24);
            add: (self shape: 48 h: 48 corners: '24,24,0,0');
            add: (self shape: 48 h: 48 corners: '0,0,24,24');
            add: (self shape: 48 h: 48 corners: '32,0,24,0');
            add: (self shape: 48 h: 48 corners: '0,24,0,24');
            add: (self shape: 48 h: 48 corners: '0,24,24,24');
            add: (self shape: 48 h: 48 corners: '24,0,24,24');
            add: (self shape: 48 h: 48 corners: '24,24,24,0');
            add: (self shape: 48 h: 48 corners: '24,24,0,24');
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'White';
                borderWidth: 1;
                width: 48;
                height: 48;
                cornerRadius: '24,24,24,0';
                rotation: 45;
                alignment: #center;
                yourself);
            add: (self shape: 48 h: 48 corners: '-24,24,-24,24');
            add: (self shape: 48 h: 48 corners: '-24,-24,-24,-24');
            add: (self shape: 48 h: 48 corners: '-24,0,0,-24');
            add: (Spacer new
                height: 24;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewSizesPage.xaml + AvatarViewSizesViewModel"
SmalltalkMVUApp subclass: #AvatarViewSizesPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewSizesPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]



AvatarViewSizesPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



AvatarViewSizesPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Mirror CommunityToolkit AvatarViewSizesPage.xaml (micro/small/default/large + font attrs)."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            alignment: #center;
            add: (Label new
                text: 'AvatarView can be set to any size and supports font properties.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'White';
                borderWidth: 1;
                width: 16;
                height: 16;
                cornerRadius: 8;
                fontSize: 6;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'White';
                borderWidth: 1;
                width: 32;
                height: 32;
                cornerRadius: 16;
                fontSize: 8;
                italic: true;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'White';
                borderWidth: 1;
                width: 64;
                height: 64;
                cornerRadius: 32;
                alignment: #center;
                yourself);
            add: (AvatarView new
                text: 'ZS';
                textColor: 'White';
                backgroundColor: 'Black';
                borderColor: 'White';
                borderWidth: 1;
                width: 128;
                height: 128;
                cornerRadius: 64;
                fontSize: 24;
                bold: true;
                alignment: #center;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI AvatarViewsPage.xaml + AvatarViewsViewModel"
SmalltalkMVUApp subclass: #AvatarViewsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

AvatarViewsPageApp >> init [
    ^ #{
        #status -> ''.
        #navigateTo -> ''
    }
]



AvatarViewsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #handleAvatarViewBindablePropertiesButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewBindableProperties'.
            next at: #navigateTo putImmutable: 'AvatarViewBindableProperties'
        ].
        #handleAvatarViewBordersButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewBorders'.
            next at: #navigateTo putImmutable: 'AvatarViewBorders'
        ].
        #handleAvatarViewColorsButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewColors'.
            next at: #navigateTo putImmutable: 'AvatarViewColors'
        ].
        #handleAvatarViewDayOfWeekButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewDayOfWeek'.
            next at: #navigateTo putImmutable: 'AvatarViewDayOfWeek'
        ].
        #handleAvatarViewGesturesButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewGestures'.
            next at: #navigateTo putImmutable: 'AvatarViewGestures'
        ].
        #handleAvatarViewImagesButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewImages'.
            next at: #navigateTo putImmutable: 'AvatarViewImages'
        ].
        #handleAvatarViewKeyboardButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewKeyboard'.
            next at: #navigateTo putImmutable: 'AvatarViewKeyboard'
        ].
        #handleAvatarViewRatingButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewRating'.
            next at: #navigateTo putImmutable: 'AvatarViewRating'
        ].
        #handleAvatarViewShadowsButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewShadows'.
            next at: #navigateTo putImmutable: 'AvatarViewShadows'
        ].
        #handleAvatarViewShapesButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewShapes'.
            next at: #navigateTo putImmutable: 'AvatarViewShapes'
        ].
        #handleAvatarViewSizesButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open AvatarViewSizes'.
            next at: #navigateTo putImmutable: 'AvatarViewSizes'
        ].
        #_ -> [ model ]
    }
]



AvatarViewsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            add: (Button new
                text: 'AvatarView Bindable Properties Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewBindablePropertiesButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Borders Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewBordersButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Colors Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewColorsButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Day of Week Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewDayOfWeekButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Gestures Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewGesturesButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Images Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewImagesButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Keyboard Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewKeyboardButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Rating Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewRatingButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Shadows Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewShadowsButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Shapes Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewShapesButtonClicked ];
                yourself);
            add: (Button new
                text: 'AvatarView Sizes Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleAvatarViewSizesButtonClicked ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI CameraViewPage.xaml + CameraViewViewModel"
SmalltalkMVUApp subclass: #CameraViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

CameraViewPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #cameras -> #( ).
        #flashMode -> ''.
        #isTorchOn -> false.
        #selectedCamera -> ''.
        #selectedResolution -> ''.
        #supportedResolutions -> #( ).
        #currentZoom -> 1.0.
        #isPreviewing -> false.
        #cameraNameText -> 'Mac camera'.
        #zoomRangeText -> ''.
        #currentZoomText -> 'Zoom: 1'.
        #flashModeText -> ''.
        #resolutionText -> ''.
        #captureSeq -> 0.
        #status -> ''
    }
]



CameraViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #tapped -> [ model at: #status putImmutable: 'tapped' ].
        #setIsTorchOn -> [ model at: #isTorchOn putImmutable: (msg at: #value) ].
        #zoomIn -> [
            | next z |
            z := (model at: #currentZoom) + 0.1.
            next := model at: #currentZoom putImmutable: z.
            next at: #currentZoomText putImmutable: ('Zoom: ' , (z asString))
        ].
        #zoomOut -> [
            | next z |
            z := (model at: #currentZoom) - 0.1.
            (z < 1) ifTrue: [ z := 1 ].
            next := model at: #currentZoom putImmutable: z.
            next at: #currentZoomText putImmutable: ('Zoom: ' , (z asString))
        ].
        #startCameraPreview -> [
            | next |
            next := model at: #isPreviewing putImmutable: true.
            next at: #status putImmutable: 'Preview started'
        ].
        #stopCameraPreview -> [
            | next |
            next := model at: #isPreviewing putImmutable: false.
            next at: #status putImmutable: 'Preview stopped'
        ].
        #captureImage -> [
            | next seq |
            ((model at: #isPreviewing) == true) ifFalse: [ ^ model at: #status putImmutable: 'Start preview before capture' ].
            seq := ((model at: #captureSeq) asNumber asInteger) + 1.
            next := model at: #captureSeq putImmutable: seq.
            next at: #status putImmutable: ('Capture #' , (seq asString))
        ].
        #_ -> [ model ]
    }
]



CameraViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "Live Mac host: CameraView isPreviewing: drives FlashCap / FaceTime preview."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (CameraView new
                isPreviewing: ((model at: #isPreviewing) == true);
                cameraName: (model at: #cameraNameText);
                captureSeq: (model at: #captureSeq);
                height: 280;
                yourself);
            add: (Label new
                text: ((model at: #flashModeText) asString);
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #resolutionText) asString);
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: 'Start';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#2E7D32';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #startCameraPreview ];
                    yourself);
                add: (Button new
                    text: 'Stop';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#C62828';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #stopCameraPreview ];
                    yourself);
                add: (Button new
                    text: 'Capture';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #captureImage ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: 'Zoom -';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #zoomOut ];
                    yourself);
                add: (Button new
                    text: 'Zoom +';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #zoomIn ];
                    yourself);
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI ImageViewPage.xaml + ImageViewPageViewModel"
SmalltalkMVUApp subclass: #ImageViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ImageViewPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #selectedImage -> 'dotnet_bot.png'.
        #status -> 'dotnet_bot.png'
    }
]



ImageViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #selectImage -> [
            | next name |
            name := (msg at: #value) asString.
            next := model at: #selectedImage putImmutable: name.
            next at: #status putImmutable: name
        ].
        #_ -> [ model ]
    }
]



ImageViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        padding: 12;
        add: (Image new
            source: (model at: #selectedImage);
            width: 180;
            height: 180;
            alignment: #center;
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            alignment: #center;
            color: #black;
            yourself);
        add: (HorizontalStack new
            spacing: 8;
            add: (Button new
                text: 'dotnet_bot';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectImage.
                        #value -> 'dotnet_bot.png'
                    }
                ];
                yourself);
            add: (Button new
                text: 'shield';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectImage.
                        #value -> 'shield.png'
                    }
                ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI DrawingViewPage.xaml + DrawingViewViewModel"
SmalltalkMVUApp subclass: #DrawingViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

DrawingViewPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #availableOutputOptions -> #( 'Lines' 'FullCanvas' ).
        #logs -> ''.
        #selectedOutputOption -> 'Lines'.
        #canvasHeight -> 200.0.
        #canvasWidth -> 300.0.
        #lineCount -> 0.
        #clearOnFinish -> false.
        #multiLineMode -> true.
        #canvasEpoch -> 0.
        #seedNonce -> 0.
        #previewNonce -> 0.
        #previewMode -> 'snapshot'.
        #status -> ''
    }
]



DrawingViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #save -> [
            | opt summary next |
            opt := model at: #selectedOutputOption.
            summary := (opt asString = 'Lines') ifTrue: [ 'Save: JustLines' ] ifFalse: [ 'Save: FullCanvas' ].
            next := model at: #logs putImmutable: (((summary , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: summary
        ].
        #setClearOnFinish -> [ model at: #clearOnFinish putImmutable: (msg at: #value) ].
        #setMultiLineMode -> [ model at: #multiLineMode putImmutable: (msg at: #value) ].
        #setSelectedOutputOption -> [ model at: #selectedOutputOption putImmutable: (msg at: #value) ].
        #drawingLineCancelled -> [
            | next |
            next := model at: #logs putImmutable: ((('DrawingLineCancelledCommand executed.' , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: 'Drawing line cancelled'
        ].
        #drawingLineCompleted -> [
            | next count |
            count := ((msg at: #value) == nil) ifTrue: [ 10 ] ifFalse: [ msg at: #value ].
            next := model at: #logs putImmutable: (((((('DrawingLineCompletedCommand executed.' , '
') , 'Line points count: ') , (count asString)) , '
') , '
') , ((model at: #logs) asString)).
            next := next at: #lineCount putImmutable: ((model at: #lineCount) + 1).
            next at: #status putImmutable: (('Line completed (' , (count asString)) , ' pts)')
        ].
        #clearLines -> [
            | next |
            next := model at: #lineCount putImmutable: 0.
            next := next at: #canvasEpoch putImmutable: ((model at: #canvasEpoch) + 1).
            next := next at: #logs putImmutable: ((('Cleared lines.' , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: 'Cleared lines'
        ].
        #addNewLine -> [
            | next |
            next := model at: #seedNonce putImmutable: ((model at: #seedNonce) + 1).
            next := next at: #lineCount putImmutable: ((model at: #lineCount) + 1).
            next := next at: #logs putImmutable: ((('AddNewLineCommand executed.' , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: 'Added random line'
        ].
        #generateImageButtonClicked -> [
            | next |
            next := model at: #previewMode putImmutable: 'random'.
            next := next at: #previewNonce putImmutable: ((model at: #previewNonce) + 1).
            next := next at: #logs putImmutable: ((('Generate Image with Random Lines.' , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: 'Generated random-line image'
        ].
        #getCurrentDrawingViewImageClicked -> [
            | next |
            next := model at: #previewMode putImmutable: 'snapshot'.
            next := next at: #previewNonce putImmutable: ((model at: #previewNonce) + 1).
            next := next at: #logs putImmutable: ((('Display current DrawingView image.' , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: 'Current drawing image displayed'
        ].
        #loadPointsButtonClicked -> [
            | next |
            next := model at: #canvasEpoch putImmutable: ((model at: #canvasEpoch) + 1).
            next := next at: #seedNonce putImmutable: ((model at: #seedNonce) + 2).
            next := next at: #lineCount putImmutable: 2.
            next := next at: #logs putImmutable: ((('Load points (2 lines).' , '
') , '
') , ((model at: #logs) asString)).
            next at: #status putImmutable: 'Loaded 2 sample lines'
        ].
        #_ -> [ model ]
    }
]



DrawingViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI DrawingViewPage — full-width ink canvas + GestureImage + Output + logs."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (HorizontalStack new
                spacing: 8;
                alignment: #stretch;
                add: (Label new
                    text: 'Clear on Finish';
                    width: 160;
                    padding: 0;
                    alignment: #end;
                    color: #black;
                    yourself);
                add: (Switch new
                    isOn: (model at: #clearOnFinish);
                    alignment: #start;
                    foregroundColor: '#919191';
                    onChange: [ :v |
                        dispatch value: #{
                            #type -> #setClearOnFinish.
                            #value -> v
                        }
                    ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                alignment: #stretch;
                add: (Label new
                    text: 'Multi-Line Mode';
                    width: 160;
                    padding: 0;
                    alignment: #end;
                    color: #black;
                    yourself);
                add: (Switch new
                    isOn: (model at: #multiLineMode);
                    alignment: #start;
                    foregroundColor: '#919191';
                    onChange: [ :v |
                        dispatch value: #{
                            #type -> #setMultiLineMode.
                            #value -> v
                        }
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Add new line';
                padding: 8;
                cornerRadius: 0;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #addNewLine ];
                yourself);
            add: (Button new
                text: 'Load points';
                padding: 8;
                cornerRadius: 0;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #loadPointsButtonClicked ];
                yourself);
            add: (Button new
                text: 'Clear all lines';
                padding: 8;
                cornerRadius: 0;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #clearLines ];
                yourself);
            add: (Button new
                text: 'Display current DrawingView image';
                padding: 8;
                cornerRadius: 0;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #getCurrentDrawingViewImageClicked ];
                yourself);
            add: (Button new
                text: 'Generate Image with Random Lines';
                padding: 8;
                cornerRadius: 0;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #generateImageButtonClicked ];
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                alignment: #stretch;
                add: (Label new
                    text: 'Output';
                    width: 80;
                    color: #black;
                    yourself);
                add: (Picker new
                    items: (model at: #availableOutputOptions);
                    selectedItem: (model at: #selectedOutputOption);
                    onSelect: [ :v |
                        dispatch value: #{
                            #type -> #setSelectedOutputOption.
                            #value -> v
                        }
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Save image';
                padding: 8;
                cornerRadius: 0;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #save ];
                yourself);
            add: (Label new
                text: 'DrawingView';
                color: #black;
                yourself);
            add: (DrawingView new
                drawingKey: 'drawingViewMain';
                height: 200;
                lineColor: 'Green';
                lineWidth: 5;
                multiLine: (model at: #multiLineMode);
                clearOnFinish: (model at: #clearOnFinish);
                clearEpoch: (model at: #canvasEpoch);
                seedNonce: (model at: #seedNonce);
                previewNonce: (model at: #previewNonce);
                previewMode: (model at: #previewMode);
                backgroundBrushStart: 'Blue';
                backgroundBrushEnd: 'Yellow';
                onLineCompleted: [ :n |
                    dispatch value: #{
                        #type -> #drawingLineCompleted.
                        #value -> n
                    }
                ];
                onLineCancelled: [ dispatch value: #drawingLineCancelled ];
                yourself);
            add: (DrawingPreview new
                drawingKey: 'drawingViewMain';
                height: 200;
                backgroundColor: 'Gray';
                yourself);
            add: (Label new
                text: ((model at: #logs) asString);
                backgroundColor: 'Gray';
                color: #black;
                height: 100;
                padding: 8;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI ExpanderPage.xaml + ExpanderViewModel"
SmalltalkMVUApp subclass: #ExpanderPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ExpanderPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #contentCreators -> #(
            'Brandon Minnick'
            'Gerald Versluis'
            'Jay Cho'
            'Kym Phillpotts'
            'Pedro Jesus'
            'Shaun Lawrence'
        ).
        #creatorResources -> #{
            'Brandon Minnick' -> 'https://codetraveler.io/'.
            'Gerald Versluis' -> 'https://blog.verslu.is/'.
            'Jay Cho' -> 'https://github.com/JoonghyunCho'.
            'Kym Phillpotts' -> 'https://kymphillpotts.com'.
            'Pedro Jesus' -> 'https://github.com/pictos'.
            'Shaun Lawrence' -> 'https://github.com/bijington'
        }.
        #creatorImages -> #{
            'Brandon Minnick' -> 'https://avatars.githubusercontent.com/u/13558917'.
            'Gerald Versluis' -> 'https://avatars.githubusercontent.com/u/939291'.
            'Jay Cho' -> 'https://avatars.githubusercontent.com/u/14328614'.
            'Kym Phillpotts' -> 'https://avatars.githubusercontent.com/u/1327346'.
            'Pedro Jesus' -> 'https://avatars.githubusercontent.com/u/20712372'.
            'Shaun Lawrence' -> 'https://avatars.githubusercontent.com/u/17139988'
        }.
        #expandedCreators -> #{ }.
        #simpleExpanded -> false.
        #nestedExpanded -> false.
        #nestedChildExpanded -> false.
        #status -> ''.
        #navigateTo -> ''
    }
]



ExpanderPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #goToCSharpSampleClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open Expander C# sample'.
            next at: #navigateTo putImmutable: 'ExpanderCSharp'
        ].
        #toggleSimpleExpanded -> [
            model at: #simpleExpanded putImmutable: (((model at: #simpleExpanded) == true) not)
        ].
        #toggleNestedExpanded -> [
            model at: #nestedExpanded putImmutable: (((model at: #nestedExpanded) == true) not)
        ].
        #toggleNestedChildExpanded -> [
            model at: #nestedChildExpanded putImmutable: (((model at: #nestedChildExpanded) == true) not)
        ].
        #toggleCreator -> [
            | name map next open |
            name := (msg at: #value) asString.
            map := model at: #expandedCreators.
            open := ((map at: name) == true) not.
            next := model at: #expandedCreators putImmutable: (map at: name putImmutable: open).
            next at: #status putImmutable: ('Expander is ' , (open ifTrue: [ 'expanded' ] ifFalse: [ 'collapsed' ]))
        ].
        #_ -> [ model ]
    }
]



ExpanderPageApp >> creatorRow: name model: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | open resource image |
    open := (((model at: #expandedCreators) at: name) == true).
    resource := ((model at: #creatorResources) at: name).
    image := ((model at: #creatorImages) at: name).
    ^ VerticalStack new
        spacing: 4;
        add: (Button new
            text: name;
            padding: 8;
            cornerRadius: 0;
            backgroundColor: #white;
            foregroundColor: #black;
            alignment: #stretch;
            onTap: [
                dispatch value: #{
                    #type -> #toggleCreator.
                    #value -> name
                }
            ];
            yourself);
        add: (open ifTrue: [
            VerticalStack new
                spacing: 6;
                padding: 8;
                add: (Label new
                    text: (resource asString);
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Image new
                    source: (image asString);
                    width: 100;
                    height: 100;
                    yourself);
                yourself
        ] ifFalse: [
            Spacer new
                height: 0;
                yourself
        ]);
        yourself
]



ExpanderPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI ExpanderPage — simple / nested expanders + CollectionView creator rows."
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 10;
            padding: 12;
            add: (Button new
                text: 'Navigate to C# Sample';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: #white;
                fontSize: 14;
                foregroundColor: #black;
                alignment: #stretch;
                onTap: [ dispatch value: #goToCSharpSampleClicked ];
                yourself);
            add: (Label new
                text: 'Simple expander';
                fontSize: 24;
                bold;
                color: #black;
                yourself);
            add: (VerticalStack new
                spacing: 4;
                add: (Button new
                    text: 'Simple Expander (Tap Me)';
                    padding: 8;
                    cornerRadius: 0;
                    backgroundColor: #white;
                    foregroundColor: #black;
                    bold;
                    alignment: #stretch;
                    onTap: [ dispatch value: #toggleSimpleExpanded ];
                    yourself);
                add: (((model at: #simpleExpanded) == true) ifTrue: [
                    VerticalStack new
                        spacing: 4;
                        padding: 8;
                        add: (Label new
                            text: 'Item 1';
                            color: #black;
                            yourself);
                        add: (Label new
                            text: 'Item 2';
                            color: #black;
                            yourself);
                        yourself
                ] ifFalse: [
                    Spacer new
                        height: 0;
                        yourself
                ]);
                yourself);
            add: (Label new
                text: 'Multi-level expander';
                fontSize: 24;
                bold;
                color: #black;
                yourself);
            add: (VerticalStack new
                spacing: 4;
                add: (Button new
                    text: 'Multi-Level Expander (Tap Me)';
                    padding: 8;
                    cornerRadius: 0;
                    backgroundColor: #white;
                    foregroundColor: #black;
                    bold;
                    alignment: #stretch;
                    onTap: [ dispatch value: #toggleNestedExpanded ];
                    yourself);
                add: (((model at: #nestedExpanded) == true) ifTrue: [
                    VerticalStack new
                        spacing: 4;
                        backgroundColor: 'LightGray';
                        padding: 8;
                        add: (Button new
                            text: 'Nested Expander (Tap Me)';
                            padding: 8;
                            cornerRadius: 0;
                            backgroundColor: '#E0E0E0';
                            foregroundColor: #black;
                            bold;
                            alignment: #stretch;
                            onTap: [ dispatch value: #toggleNestedChildExpanded ];
                            yourself);
                        add: (((model at: #nestedChildExpanded) == true) ifTrue: [
                            Label new
                                text: 'Item 1';
                                color: #black;
                                yourself
                        ] ifFalse: [
                            Spacer new
                                height: 0;
                                yourself
                        ]);
                        yourself
                ] ifFalse: [
                    Spacer new
                        height: 0;
                        yourself
                ]);
                yourself);
            add: (Label new
                text: 'Expander in CollectionView with LinearItemsLayout';
                fontSize: 24;
                bold;
                color: #black;
                yourself);
            add: (VerticalStack new
                spacing: 8;
                add: (self creatorRow: 'Brandon Minnick' model: model dispatch: dispatch);
                add: (self creatorRow: 'Gerald Versluis' model: model dispatch: dispatch);
                add: (self creatorRow: 'Jay Cho' model: model dispatch: dispatch);
                add: (self creatorRow: 'Kym Phillpotts' model: model dispatch: dispatch);
                yourself);
            add: (Label new
                text: 'Expander in CollectionView with GridItemsLayout';
                fontSize: 24;
                bold;
                color: #black;
                yourself);
            add: (VerticalStack new
                spacing: 8;
                add: (self creatorRow: 'Pedro Jesus' model: model dispatch: dispatch);
                add: (self creatorRow: 'Shaun Lawrence' model: model dispatch: dispatch);
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI ExpanderPageCS.cs"
SmalltalkMVUApp subclass: #ExpanderCSharpPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ExpanderCSharpPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #directions -> #( 'Down' 'Up' ).
        #selectedDirection -> 'Down'.
        #isExpanded -> false.
        #status -> ''
    }
]



ExpanderCSharpPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setDirection -> [ model at: #selectedDirection putImmutable: (msg at: #value) ].
        #toggleExpanded -> [
            model at: #isExpanded putImmutable: (((model at: #isExpanded) == true) not)
        ].
        #learnMore -> [ model at: #status putImmutable: 'Learn more: https://dot.net/maui' ].
        #_ -> [ model ]
    }
]



ExpanderCSharpPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            alignment: #center;
            add: (Label new
                text: 'Expander C# Sample';
                fontSize: 24;
                bold;
                alignment: #center;
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                alignment: #center;
                add: (Label new
                    text: 'Direction';
                    color: #black;
                    yourself);
                add: (Picker new
                    items: (model at: #directions);
                    selectedItem: (model at: #selectedDirection);
                    onSelect: [ :v |
                        dispatch value: #{
                            #type -> #setDirection.
                            #value -> v
                        }
                    ];
                    yourself);
                yourself);
            add: (Button new
                text: 'Expander (Tap Me)';
                padding: 10;
                cornerRadius: 0;
                backgroundColor: #white;
                foregroundColor: #black;
                bold;
                alignment: #stretch;
                onTap: [ dispatch value: #toggleExpanded ];
                yourself);
            add: (((model at: #isExpanded) == true) ifTrue: [
                VerticalStack new
                    spacing: 10;
                    padding: 10;
                    add: (Image new
                        source: 'https://avatars.githubusercontent.com/u/9011267?v=4';
                        width: 120;
                        height: 120;
                        yourself);
                    add: (Label new
                        text: '.NET Multi-platform App UI (.NET MAUI) is a cross-platform framework for creating mobile and desktop apps with C# and XAML.';
                        italic;
                        color: #black;
                        yourself);
                    add: (Button new
                        text: 'Learn more';
                        padding: 10;
                        backgroundColor: #white;
                        foregroundColor: #black;
                        onTap: [ dispatch value: #learnMore ];
                        yourself);
                    yourself
            ] ifFalse: [
                Spacer new
                    height: 0;
                    yourself
            ]);
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI LazyViewPage.xaml + LazyViewViewModel"
SmalltalkMVUApp subclass: #LazyViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

LazyViewPageApp >> init [
    ^ #{
        #hasLazyViewLoaded -> false.
        #userLazyViewLoaded -> false.
        #status -> ''
    }
]



LazyViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #loadLazyView_Clicked -> [
            ((model at: #userLazyViewLoaded putImmutable: true) at: #hasLazyViewLoaded putImmutable: true) at: #status putImmutable: 'Lazy view loaded'
        ].
        #_ -> [ model ]
    }
]



LazyViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        padding: 12;
        add: (VerticalStack new
            spacing: 12;
            add: (Label new
                text: 'This page demonstrates the LazyView. It instantiates ''MyView'' in 3 different ways.';
                padding: 10;
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'With Page Initialization';
                padding: 10;
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 8;
                add: (Label new
                    text: 'MyView (loaded with page)';
                    yourself);
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (Label new
                text: 'Lazy Loading After Page Activation';
                padding: 10;
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ('HasLazyViewLoaded = ' , ((model at: #hasLazyViewLoaded) asString));
                padding: 10;
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 8;
                add: (Label new
                    text: 'MyView (activation lazy)';
                    yourself);
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (Label new
                text: 'Lazy Loading Based On User Action';
                padding: 10;
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ('HasLazyViewLoaded = ' , ((model at: #userLazyViewLoaded) asString));
                padding: 10;
                alignment: #center;
                fontSize: 12;
                color: '#1C1C1E';
                yourself);
            add: (Button new
                text: 'Load View Now';
                padding: 14;
                cornerRadius: 8;
                width: 200;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #loadLazyView_Clicked ];
                yourself);
            add: (((model at: #userLazyViewLoaded) == true) ifTrue: [
                Card new
                    padding: 8;
                    add: (Label new
                        text: 'MyView (user-loaded)';
                        yourself);
                    yourself
            ] ifFalse: [
                Card new
                    padding: 8;
                    add: (Label new
                        text: 'LazyView placeholder';
                        color: '#9E9E9E';
                        yourself);
                    yourself
            ]);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MediaElementCarouselViewPage.xaml + MediaElementCarouselViewViewModel"
SmalltalkMVUApp subclass: #MediaElementCarouselViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MediaElementCarouselViewPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #itemSource -> #( 'Big Buck Bunny' 'Elephant Dream' 'Sintel' ).
        #selectedIndex -> 1.
        #status -> 'Big Buck Bunny'
    }
]



MediaElementCarouselViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #selectItem -> [
            | next name |
            name := (msg at: #value) asString.
            next := model at: #status putImmutable: name.
            next at: #selectedIndex putImmutable: 0
        ].
        #_ -> [ model ]
    }
]



MediaElementCarouselViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        padding: 12;
        add: (Label new
            text: 'This page demonstrates that the MediaElement can be used inside of a DataTemplate';
            padding: 12;
            alignment: #center;
            color: #black;
            yourself);
        add: (Card new
            height: 160;
            cornerRadius: 8;
            backgroundColor: '#1C1C1E';
            padding: 12;
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: '#FFFFFF';
                yourself);
            yourself);
        add: (VerticalStack new
            spacing: 6;
            add: (Button new
                text: 'Big Buck Bunny';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectItem.
                        #value -> 'Big Buck Bunny'
                    }
                ];
                yourself);
            add: (Button new
                text: 'Elephant Dream';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectItem.
                        #value -> 'Elephant Dream'
                    }
                ];
                yourself);
            add: (Button new
                text: 'Sintel';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectItem.
                        #value -> 'Sintel'
                    }
                ];
                yourself);
            yourself);
        add: (Label new
            text: 'Swipe Left or Right to see next video';
            alignment: #center;
            italic;
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI MediaElementCollectionViewPage.xaml + MediaElementCollectionViewViewModel"
SmalltalkMVUApp subclass: #MediaElementCollectionViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MediaElementCollectionViewPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #itemSource -> #( 'Clip A' 'Clip B' 'Clip C' 'Clip D' ).
        #selectedClip -> 'Clip A'.
        #status -> 'Clip A'
    }
]



MediaElementCollectionViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #selectClip -> [
            | next name |
            name := (msg at: #value) asString.
            next := model at: #selectedClip putImmutable: name.
            next at: #status putImmutable: ('Playing ' , name)
        ].
        #_ -> [ model ]
    }
]



MediaElementCollectionViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (Label new
                text: 'This page demonstrates that the MediaElement can be used inside of a DataTemplate';
                padding: 12;
                alignment: #center;
                color: #black;
                yourself);
            add: (Card new
                height: 140;
                cornerRadius: 8;
                backgroundColor: '#1C1C1E';
                padding: 12;
                add: (Label new
                    text: ((model at: #selectedClip) asString);
                    alignment: #center;
                    color: '#FFFFFF';
                    yourself);
                yourself);
            add: (Button new
                text: 'Clip A';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectClip.
                        #value -> 'Clip A'
                    }
                ];
                yourself);
            add: (Button new
                text: 'Clip B';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectClip.
                        #value -> 'Clip B'
                    }
                ];
                yourself);
            add: (Button new
                text: 'Clip C';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectClip.
                        #value -> 'Clip C'
                    }
                ];
                yourself);
            add: (Button new
                text: 'Clip D';
                padding: 10;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                onTap: [
                    dispatch value: #{
                        #type -> #selectClip.
                        #value -> 'Clip D'
                    }
                ];
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MediaElementFromStreamPage.xaml + MediaElementFromStreamViewModel"
SmalltalkMVUApp subclass: #MediaElementFromStreamPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MediaElementFromStreamPageApp >> init [
    ^ #{
        #shouldMute -> false.
        #position -> '0:00'.
        #duration -> '0:00'.
        #shouldShowPlaybackControls -> true.
        #shouldLoopPlayback -> false.
        #shouldKeepScreenOn -> false.
        #isPlaying -> false.
        #sourceLabel -> 'Stream not loaded'.
        #status -> 'Ready'
    }
]



MediaElementFromStreamPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setShouldKeepScreenOn -> [ model at: #shouldKeepScreenOn putImmutable: (msg at: #value) ].
        #setShouldLoopPlayback -> [ model at: #shouldLoopPlayback putImmutable: (msg at: #value) ].
        #setShouldShowPlaybackControls -> [ model at: #shouldShowPlaybackControls putImmutable: (msg at: #value) ].
        #changeAspectClicked -> [ model at: #status putImmutable: 'Aspect toggled' ].
        #muteClicked -> [
            | next muted |
            muted := ((model at: #shouldMute) == true) not.
            next := model at: #shouldMute putImmutable: muted.
            next at: #status putImmutable: (muted ifTrue: [ 'Muted' ] ifFalse: [ 'Unmuted' ])
        ].
        #openVideoClicked -> [
            | next |
            next := model at: #sourceLabel putImmutable: 'Opened local video stream'.
            next at: #status putImmutable: 'Opened video stream'
        ].
        #pauseClicked -> [
            | next |
            next := model at: #isPlaying putImmutable: false.
            next at: #status putImmutable: 'Paused'
        ].
        #playClicked -> [
            | next |
            next := model at: #isPlaying putImmutable: true.
            next at: #status putImmutable: 'Playing stream'
        ].
        #recordVideoClicked -> [
            | next |
            next := model at: #sourceLabel putImmutable: 'Recorded stream'.
            next at: #status putImmutable: 'Recording simulated'
        ].
        #speedMinusClicked -> [ model at: #status putImmutable: 'Speed -' ].
        #speedPlusClicked -> [ model at: #status putImmutable: 'Speed +' ].
        #stopClicked -> [
            | next |
            next := model at: #isPlaying putImmutable: false.
            next := next at: #position putImmutable: '0:00'.
            next at: #status putImmutable: 'Stopped'
        ].
        #volumeMinusClicked -> [ model at: #status putImmutable: 'Volume -' ].
        #volumePlusClicked -> [ model at: #status putImmutable: 'Volume +' ].
        #_ -> [ model ]
    }
]



MediaElementFromStreamPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 8;
            add: (Card new
                height: 160;
                cornerRadius: 8;
                backgroundColor: '#1C1C1E';
                padding: 12;
                add: (Label new
                    text: 'Media';
                    alignment: #center;
                    color: '#FFFFFF';
                    yourself);
                yourself);
            add: (HorizontalStack new
                padding: 0;
                add: (Label new
                    text: '';
                    alignment: #center;
                    color: #black;
                    yourself);
                yourself);
            add: (VerticalStack new
                spacing: 8;
                padding: 0;
                add: (HorizontalStack new
                    spacing: 5;
                    add: (Button new
                        text: 'Play';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #playClicked ];
                        yourself);
                    add: (Button new
                        text: 'Pause';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #pauseClicked ];
                        yourself);
                    add: (Button new
                        text: 'Stop';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #stopClicked ];
                        yourself);
                    add: ((model at: #shouldMuteTrigger) match: #{
                        #Normal -> [
                            Button new
                                text: 'Mute';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #muteClicked ];
                                yourself
                        ].
                        #Triggered -> [
                            Button new
                                text: 'Mute';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #muteClicked ];
                                yourself
                        ].
                        #_ -> [
                            Button new
                                text: 'Mute';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #muteClicked ];
                                yourself
                        ]
                    });
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: 'Vol -';
                    padding: 8;
                    cornerRadius: 6;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #volumeMinusClicked ];
                    yourself);
                add: (Label new
                    text: 'Volume';
                    alignment: #center;
                    yourself);
                add: (Button new
                    text: 'Vol +';
                    padding: 8;
                    cornerRadius: 6;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #volumePlusClicked ];
                    yourself);
                yourself);
            add: (VerticalStack new
                spacing: 8;
                add: (HorizontalStack new
                    spacing: 8;
                    add: (Label new
                        text: ((model at: #position) asString);
                        alignment: #start;
                        color: #black;
                        yourself);
                    add: (Label new
                        text: ((model at: #duration) asString);
                        alignment: #end;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (VerticalStack new
                padding: 0;
                spacing: 5;
                add: (HorizontalStack new
                    spacing: 5;
                    alignment: #center;
                    add: (Button new
                        text: 'Open Video';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        alignment: #stretch;
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        onTap: [ dispatch value: #openVideoClicked ];
                        yourself);
                    add: (Button new
                        text: 'Record Video';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        alignment: #stretch;
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        onTap: [ dispatch value: #recordVideoClicked ];
                        yourself);
                    yourself);
                add: (Button new
                    text: 'Change Aspect';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #changeAspectClicked ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                padding: 0;
                spacing: 5;
                add: (Label new
                    text: 'Speed:';
                    padding: 20;
                    color: #black;
                    yourself);
                add: (Button new
                    text: '-';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #speedMinusClicked ];
                    yourself);
                add: (Button new
                    text: '+';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #speedPlusClicked ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                padding: 0;
                spacing: 5;
                add: (Label new
                    text: 'Volume:';
                    padding: 20;
                    color: #black;
                    yourself);
                add: (Button new
                    text: '-';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #volumeMinusClicked ];
                    yourself);
                add: (Button new
                    text: '+';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #volumePlusClicked ];
                    yourself);
                yourself);
            add: (VerticalStack new
                spacing: 0;
                add: (HorizontalStack new
                    padding: 0;
                    add: (Switch new
                        isOn: (model at: #shouldShowPlaybackControls);
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #setShouldShowPlaybackControls.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Show playback controls';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                add: (HorizontalStack new
                    padding: 0;
                    add: (Switch new
                        isOn: (model at: #shouldLoopPlayback);
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #setShouldLoopPlayback.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Loop media';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                add: (HorizontalStack new
                    add: (Switch new
                        isOn: (model at: #shouldKeepScreenOn);
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #setShouldKeepScreenOn.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Keep screen on';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MediaElementPage.xaml + MediaElementViewModel"
SmalltalkMVUApp subclass: #MediaElementPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MediaElementPageApp >> init [
    ^ #{
        #shouldMute -> false.
        #shouldMuteTrigger -> false.
        #position -> '0:00'.
        #duration -> '0:00'.
        #shouldShowPlaybackControls -> true.
        #shouldLoopPlayback -> false.
        #shouldKeepScreenOn -> false.
        #isPlaying -> false.
        #playbackSpeed -> 1.0.
        #volume -> 1.0.
        #sourceLabel -> 'Big Buck Bunny'.
        #status -> 'Ready'
    }
]



MediaElementPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setShouldKeepScreenOn -> [ model at: #shouldKeepScreenOn putImmutable: (msg at: #value) ].
        #setShouldLoopPlayback -> [ model at: #shouldLoopPlayback putImmutable: (msg at: #value) ].
        #setShouldShowPlaybackControls -> [ model at: #shouldShowPlaybackControls putImmutable: (msg at: #value) ].
        #addHeaderClicked -> [ model at: #status putImmutable: 'Header added' ].
        #changeAspectClicked -> [ model at: #status putImmutable: 'Aspect toggled' ].
        #changeSourceClicked -> [
            | next label |
            label := (((model at: #sourceLabel) asString) = 'Big Buck Bunny') ifTrue: [ 'Elephant Dream' ] ifFalse: [ 'Big Buck Bunny' ].
            next := model at: #sourceLabel putImmutable: label.
            next at: #status putImmutable: ('Source: ' , label)
        ].
        #clearHeadersClicked -> [ model at: #status putImmutable: 'Headers cleared' ].
        #customUrlLoadButtonClicked -> [ model at: #status putImmutable: 'Custom URL load requested' ].
        #displayPopup -> [ model at: #status putImmutable: 'Media popup requested' ].
        #muteClicked -> [
            | next muted |
            muted := ((model at: #shouldMute) == true) not.
            next := model at: #shouldMute putImmutable: muted.
            next at: #status putImmutable: (muted ifTrue: [ 'Muted' ] ifFalse: [ 'Unmuted' ])
        ].
        #pauseClicked -> [
            | next |
            next := model at: #isPlaying putImmutable: false.
            next at: #status putImmutable: 'Paused'
        ].
        #playClicked -> [
            | next |
            next := model at: #isPlaying putImmutable: true.
            next at: #status putImmutable: 'Playing'
        ].
        #speedMinusClicked -> [
            | next speed |
            speed := (model at: #playbackSpeed) - 0.25.
            (speed < 0.25) ifTrue: [ speed := 0.25 ].
            next := model at: #playbackSpeed putImmutable: speed.
            next at: #status putImmutable: ('Speed ' , (speed asString))
        ].
        #speedPlusClicked -> [
            | next speed |
            speed := (model at: #playbackSpeed) + 0.25.
            (speed > 2.0) ifTrue: [ speed := 2.0 ].
            next := model at: #playbackSpeed putImmutable: speed.
            next at: #status putImmutable: ('Speed ' , (speed asString))
        ].
        #stopClicked -> [
            | next |
            next := model at: #isPlaying putImmutable: false.
            next := next at: #position putImmutable: '0:00'.
            next at: #status putImmutable: 'Stopped'
        ].
        #volumeMinusClicked -> [
            | next vol |
            vol := (model at: #volume) - 0.1.
            (vol < 0) ifTrue: [ vol := 0 ].
            next := model at: #volume putImmutable: vol.
            next at: #status putImmutable: ('Volume ' , (vol asString))
        ].
        #volumePlusClicked -> [
            | next vol |
            vol := (model at: #volume) + 0.1.
            (vol > 1) ifTrue: [ vol := 1 ].
            next := model at: #volume putImmutable: vol.
            next at: #status putImmutable: ('Volume ' , (vol asString))
        ].
        #_ -> [ model ]
    }
]



MediaElementPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 8;
            add: (Card new
                height: 160;
                cornerRadius: 8;
                backgroundColor: '#1C1C1E';
                padding: 12;
                add: (Label new
                    text: 'Media';
                    alignment: #center;
                    color: '#FFFFFF';
                    yourself);
                yourself);
            add: (HorizontalStack new
                padding: 0;
                add: (Label new
                    text: '';
                    alignment: #center;
                    color: #black;
                    yourself);
                yourself);
            add: (VerticalStack new
                spacing: 8;
                padding: 0;
                add: (HorizontalStack new
                    spacing: 5;
                    add: (Button new
                        text: 'Play';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #playClicked ];
                        yourself);
                    add: (Button new
                        text: 'Pause';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #pauseClicked ];
                        yourself);
                    add: (Button new
                        text: 'Stop';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #stopClicked ];
                        yourself);
                    add: ((model at: #shouldMuteTrigger) match: #{
                        #Normal -> [
                            Button new
                                text: 'Mute';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #muteClicked ];
                                yourself
                        ].
                        #Triggered -> [
                            Button new
                                text: 'Mute';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #muteClicked ];
                                yourself
                        ].
                        #_ -> [
                            Button new
                                text: 'Mute';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #muteClicked ];
                                yourself
                        ]
                    });
                    add: (Button new
                        text: 'Popup';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #displayPopup ];
                        yourself);
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: 'Vol -';
                    padding: 8;
                    cornerRadius: 6;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #volumeMinusClicked ];
                    yourself);
                add: (Label new
                    text: 'Volume';
                    alignment: #center;
                    yourself);
                add: (Button new
                    text: 'Vol +';
                    padding: 8;
                    cornerRadius: 6;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #volumePlusClicked ];
                    yourself);
                yourself);
            add: (VerticalStack new
                spacing: 8;
                add: (HorizontalStack new
                    spacing: 8;
                    add: (Label new
                        text: ((model at: #position) asString);
                        alignment: #start;
                        color: #black;
                        yourself);
                    add: (Label new
                        text: ((model at: #duration) asString);
                        alignment: #end;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (VerticalStack new
                padding: 0;
                spacing: 5;
                add: (Button new
                    text: 'Change Source';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #changeSourceClicked ];
                    yourself);
                add: (VerticalStack new
                    spacing: 8;
                    add: (HorizontalStack new
                        spacing: 5;
                        add: (TextField new
                            backgroundColor: '#FAFAFA';
                            alignment: #stretch;
                            placeholder: 'Enter URL';
                            foregroundColor: '#000000';
                            yourself);
                        add: (Button new
                            text: 'Load';
                            padding: 14;
                            cornerRadius: 8;
                            backgroundColor: '#1976D2';
                            fontSize: 14;
                            foregroundColor: '#FFFFFF';
                            alignment: #stretch;
                            onTap: [ dispatch value: #customUrlLoadButtonClicked ];
                            yourself);
                        yourself);
                    yourself);
                add: (Button new
                    text: 'Change Aspect';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #changeAspectClicked ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                padding: 0;
                spacing: 5;
                add: (Label new
                    text: 'Speed:';
                    padding: 20;
                    color: #black;
                    yourself);
                add: (Button new
                    text: '-';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #speedMinusClicked ];
                    yourself);
                add: (Button new
                    text: '+';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #speedPlusClicked ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                padding: 0;
                spacing: 5;
                add: (Label new
                    text: 'Volume:';
                    padding: 20;
                    color: #black;
                    yourself);
                add: (Button new
                    text: '-';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #volumeMinusClicked ];
                    yourself);
                add: (Button new
                    text: '+';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [ dispatch value: #volumePlusClicked ];
                    yourself);
                yourself);
            add: (VerticalStack new
                spacing: 0;
                add: (HorizontalStack new
                    padding: 0;
                    add: (Switch new
                        isOn: (model at: #shouldShowPlaybackControls);
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #setShouldShowPlaybackControls.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Show playback controls';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                add: (HorizontalStack new
                    padding: 0;
                    add: (Switch new
                        isOn: (model at: #shouldLoopPlayback);
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #setShouldLoopPlayback.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Loop media';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                add: (HorizontalStack new
                    add: (Switch new
                        isOn: (model at: #shouldKeepScreenOn);
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #setShouldKeepScreenOn.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Keep screen on';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                add: (HorizontalStack new
                    padding: 0;
                    add: (Switch new
                        isOn: false;
                        padding: 0;
                        onChange: [ :val |
                            dispatch value: #{
                                #type -> #customHeadersToggled.
                                #value -> val
                            }
                        ];
                        foregroundColor: 'LimeGreen';
                        yourself);
                    add: (Label new
                        text: 'Custom HTTP headers';
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                add: (VerticalStack new
                    padding: 0;
                    spacing: 5;
                    opacity: 0;
                    add: (VerticalStack new
                        spacing: 8;
                        add: (HorizontalStack new
                            spacing: 5;
                            add: (TextField new
                                backgroundColor: '#FAFAFA';
                                alignment: #stretch;
                                placeholder: 'Header name';
                                foregroundColor: '#000000';
                                yourself);
                            add: (TextField new
                                backgroundColor: '#FAFAFA';
                                alignment: #stretch;
                                placeholder: 'Header value';
                                foregroundColor: '#000000';
                                yourself);
                            add: (Button new
                                text: '+';
                                padding: 14;
                                cornerRadius: 8;
                                backgroundColor: '#1976D2';
                                fontSize: 14;
                                foregroundColor: '#FFFFFF';
                                alignment: #stretch;
                                onTap: [ dispatch value: #addHeaderClicked ];
                                yourself);
                            yourself);
                        yourself);
                    add: (Label new
                        text: 'No headers defined';
                        fontSize: 12;
                        color: #gray;
                        yourself);
                    add: (Button new
                        text: 'Clear All Headers';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#1976D2';
                        fontSize: 14;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ dispatch value: #clearHeadersClicked ];
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI MediaElementsPage.xaml + MediaElementsViewModel"
SmalltalkMVUApp subclass: #MediaElementsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

MediaElementsPageApp >> init [
    ^ #{
        #status -> ''.
        #navigateTo -> ''
    }
]



MediaElementsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #handleMediaElementButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open MediaElement'.
            next at: #navigateTo putImmutable: 'MediaElement'
        ].
        #handleMediaElementCarouselViewButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open MediaElementCarouselView'.
            next at: #navigateTo putImmutable: 'MediaElementCarouselView'
        ].
        #handleMediaElementCollectionViewButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open MediaElementCollectionView'.
            next at: #navigateTo putImmutable: 'MediaElementCollectionView'
        ].
        #handleMediaElementFromStreamButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open MediaElementFromStream'.
            next at: #navigateTo putImmutable: 'MediaElementFromStream'
        ].
        #handleMediaElementMultipleWindowsButtonClicked -> [ model at: #status putImmutable: 'Media Element Multiple Windows' ].
        #_ -> [ model ]
    }
]



MediaElementsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            spacing: 12;
            add: (Button new
                text: 'MediaElement';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleMediaElementButtonClicked ];
                yourself);
            add: (Button new
                text: 'MediaElement from Stream';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleMediaElementFromStreamButtonClicked ];
                yourself);
            add: (Button new
                text: 'MediaElement in a Multi-Window Application';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleMediaElementMultipleWindowsButtonClicked ];
                yourself);
            add: (Button new
                text: 'MediaElement in CarouselView';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleMediaElementCarouselViewButtonClicked ];
                yourself);
            add: (Button new
                text: 'MediaElement in CollectionView';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleMediaElementCollectionViewButtonClicked ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI PopupLayoutAlignmentPage.xaml + PopupLayoutAlignmentViewModel"
SmalltalkMVUApp subclass: #PopupLayoutAlignmentPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

PopupLayoutAlignmentPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #popupWidth -> '100'.
        #popupHeight -> '100'.
        #horizontal -> 'Start'.
        #vertical -> 'Start'.
        #isPopupOpen -> false.
        #status -> ''
    }
]



PopupLayoutAlignmentPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setWidth -> [ model at: #popupWidth putImmutable: (msg at: #value) ].
        #setHeight -> [ model at: #popupHeight putImmutable: (msg at: #value) ].
        #setHorizontal -> [ model at: #horizontal putImmutable: (msg at: #value) ].
        #setVertical -> [ model at: #vertical putImmutable: (msg at: #value) ].
        #showPopupButtonClicked -> [
            | next |
            next := model at: #isPopupOpen putImmutable: true.
            next at: #status putImmutable: 'Popup'
        ].
        #closePopup -> [
            (model at: #isPopupOpen putImmutable: false) at: #status putImmutable: 'Popup closed'
        ].
        #_ -> [ model ]
    }
]



PopupLayoutAlignmentPageApp >> alignSymbol: name [
    <protocol: 'ui-views'>
    ^ name asString match: #{
        'Start' -> [ #start ].
        'Center' -> [ #center ].
        'End' -> [ #end ].
        #_ -> [ #center ]
    }
]



PopupLayoutAlignmentPageApp >> radio: label selected: selected group: groupName msg: msgSymbol value: value dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI RadioButton + Content caption; exclusive via group:."
    ^ RadioButton new
        text: label;
        isChecked: selected;
        group: groupName;
        color: '#1C1C1E';
        onChange: [ :on |
            (on == true) ifTrue: [
                dispatch value: #{
                    #type -> msgSymbol.
                    #value -> value
                }
            ]
        ];
        yourself
]



PopupLayoutAlignmentPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body layer w h |
    w := (model at: #popupWidth) asString.
    h := (model at: #popupHeight) asString.
    body := VerticalStack new
        spacing: 8;
        padding: 20;
        add: (Label new
            text: 'Popup allows you to position it on the page using its HorizontalOptions and VerticalOptions';
            alignment: #center;
            color: #black;
            yourself);
        add: (HorizontalStack new
            spacing: 5;
            add: (Label new
                text: 'Width';
                fontSize: 12;
                bold;
                color: #black;
                yourself);
            add: (TextField new
                text: w;
                backgroundColor: '#FAFAFA';
                foregroundColor: '#000000';
                onChange: [ :v |
                    dispatch value: #{
                        #type -> #setWidth.
                        #value -> v
                    }
                ];
                yourself);
            add: (Label new
                text: 'Height';
                fontSize: 12;
                bold;
                color: #black;
                yourself);
            add: (TextField new
                text: h;
                backgroundColor: '#FAFAFA';
                foregroundColor: '#000000';
                onChange: [ :v |
                    dispatch value: #{
                        #type -> #setHeight.
                        #value -> v
                    }
                ];
                yourself);
            yourself);
        add: (Label new
            text: 'HorizontalOptions';
            bold;
            color: #black;
            yourself);
        add: (HorizontalStack new
            spacing: 24;
            add: (self radio: 'Start' selected: (((model at: #horizontal) asString) = 'Start') group: 'HorizontalLayoutOptions' msg: #setHorizontal value: 'Start' dispatch: dispatch);
            add: (self radio: 'Center' selected: (((model at: #horizontal) asString) = 'Center') group: 'HorizontalLayoutOptions' msg: #setHorizontal value: 'Center' dispatch: dispatch);
            add: (self radio: 'End' selected: (((model at: #horizontal) asString) = 'End') group: 'HorizontalLayoutOptions' msg: #setHorizontal value: 'End' dispatch: dispatch);
            yourself);
        add: (Label new
            text: 'VerticalOptions';
            bold;
            color: #black;
            yourself);
        add: (HorizontalStack new
            spacing: 24;
            add: (self radio: 'Start' selected: (((model at: #vertical) asString) = 'Start') group: 'VerticalLayoutOptions' msg: #setVertical value: 'Start' dispatch: dispatch);
            add: (self radio: 'Center' selected: (((model at: #vertical) asString) = 'Center') group: 'VerticalLayoutOptions' msg: #setVertical value: 'Center' dispatch: dispatch);
            add: (self radio: 'End' selected: (((model at: #vertical) asString) = 'End') group: 'VerticalLayoutOptions' msg: #setVertical value: 'End' dispatch: dispatch);
            yourself);
        add: (Button new
            text: 'Show Popup';
            padding: 14;
            cornerRadius: 8;
            backgroundColor: #blue;
            fontSize: 14;
            foregroundColor: #white;
            onTap: [ dispatch value: #showPopupButtonClicked ];
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            color: #black;
            yourself);
        yourself.
    ((model at: #isPopupOpen) == true) ifFalse: [ ^ body ].
    layer := ModalLayer new
        backgroundColor: '#66000000';
        horizontalAlignment: (self alignSymbol: (model at: #horizontal));
        verticalAlignment: (self alignSymbol: (model at: #vertical));
        onDismiss: [ dispatch value: #closePopup ];
        add: (Card new
            width: (w asNumber asInteger);
            height: (h asNumber asInteger);
            padding: 8;
            cornerRadius: 4;
            backgroundColor: '#FFFFFF';
            borderThickness: 0;
            add: (Label new
                text: 'Popup';
                alignment: #center;
                color: #black;
                yourself);
            yourself);
        yourself.
    ^ Overlay new
        add: body;
        add: layer;
        yourself
]



"Migrated from MAUI PopupPositionPage.xaml + PopupPositionViewModel"
SmalltalkMVUApp subclass: #PopupPositionPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

PopupPositionPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isPopupOpen -> false.
        #lastPopupPosition -> 'Center'.
        #status -> ''
    }
]



PopupPositionPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #displayPopup -> [
            | pos next |
            pos := (msg at: #value) asString.
            next := model at: #lastPopupPosition putImmutable: pos.
            next := next at: #isPopupOpen putImmutable: true.
            next at: #status putImmutable: ('Popup at ' , pos)
        ].
        #closePopup -> [
            (model at: #isPopupOpen putImmutable: false) at: #status putImmutable: 'Popup closed'
        ].
        #_ -> [ model ]
    }
]



PopupPositionPageApp >> alignFor: pos [
    <protocol: 'ui-views'>
    ^ pos asString match: #{
        'TopLeft' -> [
            #{
                #h -> #start.
                #v -> #top
            }
        ].
        'Top' -> [
            #{
                #h -> #center.
                #v -> #top
            }
        ].
        'TopRight' -> [
            #{
                #h -> #end.
                #v -> #top
            }
        ].
        'Left' -> [
            #{
                #h -> #start.
                #v -> #center
            }
        ].
        'Center' -> [
            #{
                #h -> #center.
                #v -> #center
            }
        ].
        'Right' -> [
            #{
                #h -> #end.
                #v -> #center
            }
        ].
        'BottomLeft' -> [
            #{
                #h -> #start.
                #v -> #bottom
            }
        ].
        'Bottom' -> [
            #{
                #h -> #center.
                #v -> #bottom
            }
        ].
        'BottomRight' -> [
            #{
                #h -> #end.
                #v -> #bottom
            }
        ].
        #_ -> [
            #{
                #h -> #center.
                #v -> #center
            }
        ]
    }
]



PopupPositionPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body layer align |
    "MAUI PopupPositionPage: 3×3 arrows open a 100×100 green popup at LayoutOptions."
    body := ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            alignment: #center;
            add: (Label new
                text: 'Popups can be positioned anywhere on the screen using VerticalOptions and HorizontalOptions. Tap the arrows below to see how this works.';
                padding: 15;
                alignment: #center;
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                alignment: #center;
                add: (Button new
                    text: '↖';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'TopLeft'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '↑';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'Top'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '↗';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'TopRight'
                        }
                    ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                alignment: #center;
                add: (Button new
                    text: '←';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'Left'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '⚬';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'Center'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '→';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'Right'
                        }
                    ];
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 12;
                alignment: #center;
                add: (Button new
                    text: '↙';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'BottomLeft'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '↓';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'Bottom'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '↘';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 18;
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #displayPopup.
                            #value -> 'BottomRight'
                        }
                    ];
                    yourself);
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: #black;
                yourself);
            yourself);
        yourself.
    ((model at: #isPopupOpen) == true) ifFalse: [ ^ body ].
    align := self alignFor: (model at: #lastPopupPosition).
    layer := ModalLayer new
        backgroundColor: '#00000000';
        horizontalAlignment: (align at: #h);
        verticalAlignment: (align at: #v);
        onDismiss: [ dispatch value: #closePopup ];
        add: (Card new
            width: 100;
            height: 100;
            padding: 0;
            cornerRadius: 8;
            backgroundColor: '#008000';
            borderColor: '#FFFFFF';
            borderThickness: 1;
            shadowColor: '#000000';
            shadowOpacity: 0.4;
            shadowRadius: 10;
            shadowOffset: '0,4';
            add: (Label new
                text: 'This Text Should Be Centered';
                alignment: #center;
                color: '#FFFFFF';
                fontSize: 12;
                yourself);
            yourself);
        yourself.
    ^ Overlay new
        add: body;
        add: layer;
        yourself
]



"Migrated from MAUI PopupSizingIssuesPage.xaml + PopupSizingIssuesViewModel"
SmalltalkMVUApp subclass: #PopupSizingIssuesPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

PopupSizingIssuesPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #containers -> #(
            'HorizontalStackLayout'
            'VerticalStackLayout'
            'Border'
            'Grid'
            'CollectionView'
        ).
        #selectedContainer -> 'VerticalStackLayout'.
        #padding -> 6.
        #margin -> 12.
        #isPopupOpen -> false.
        #status -> ''
    }
]



PopupSizingIssuesPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setMargin -> [ model at: #margin putImmutable: (msg at: #value) ].
        #setPadding -> [ model at: #padding putImmutable: (msg at: #value) ].
        #selectContainer -> [
            | next name |
            name := (msg at: #value) asString.
            next := model at: #selectedContainer putImmutable: name.
            next at: #status putImmutable: ('Container: ' , name)
        ].
        #showPopup -> [
            | next |
            next := model at: #isPopupOpen putImmutable: true.
            next at: #status putImmutable: ('Popup in ' , ((model at: #selectedContainer) asString))
        ].
        #closePopup -> [
            (model at: #isPopupOpen putImmutable: false) at: #status putImmutable: 'Popup closed'
        ].
        #_ -> [ model ]
    }
]



PopupSizingIssuesPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body selected pad marg layer |
    selected := (model at: #selectedContainer) asString.
    pad := (model at: #padding) asNumber asInteger.
    marg := (model at: #margin) asNumber asInteger.
    body := ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (Label new
                text: 'Select a container to show a popup';
                color: #black;
                yourself);
            add: (VerticalStack new
                spacing: 6;
                add: (Button new
                    text: 'HorizontalStackLayout';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((selected = 'HorizontalStackLayout') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #selectContainer.
                            #value -> 'HorizontalStackLayout'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'VerticalStackLayout';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((selected = 'VerticalStackLayout') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #selectContainer.
                            #value -> 'VerticalStackLayout'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Border';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((selected = 'Border') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #selectContainer.
                            #value -> 'Border'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Grid';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((selected = 'Grid') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #selectContainer.
                            #value -> 'Grid'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'CollectionView';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: ((selected = 'CollectionView') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #selectContainer.
                            #value -> 'CollectionView'
                        }
                    ];
                    yourself);
                yourself);
            add: (Label new
                text: ('Padding: ' , (pad asString));
                color: #black;
                yourself);
            add: (Slider new
                value: pad;
                minimum: 0;
                maximum: 40;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setPadding.
                        #value -> val
                    }
                ];
                yourself);
            add: (Label new
                text: ('Margin: ' , (marg asString));
                color: #black;
                yourself);
            add: (Slider new
                value: marg;
                minimum: 0;
                maximum: 40;
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setMargin.
                        #value -> val
                    }
                ];
                yourself);
            add: (Button new
                text: 'Show Popup';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #showPopup ];
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                color: #black;
                yourself);
            yourself);
        yourself.
    ((model at: #isPopupOpen) == true) ifFalse: [ ^ body ].
    layer := ModalLayer new
        backgroundColor: '#66000000';
        onDismiss: [ dispatch value: #closePopup ];
        add: (Card new
            padding: pad;
            cornerRadius: 12;
            backgroundColor: '#FFFFFF';
            borderThickness: 0;
            add: (VerticalStack new
                spacing: 8;
                add: (Label new
                    text: ('Container: ' , selected);
                    alignment: #center;
                    bold;
                    color: #black;
                    yourself);
                add: (Label new
                    text: 'Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua.';
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Label new
                    text: ((('Padding ' , (pad asString)) , ' / Margin ') , (marg asString));
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Button new
                    text: 'Close';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #closePopup ];
                    yourself);
                yourself);
            yourself);
        yourself.
    ^ Overlay new
        add: body;
        add: layer;
        yourself
]



"Migrated from MAUI PopupsPage.xaml + PopupsViewModel"
SmalltalkMVUApp subclass: #PopupsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

PopupsPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #pageOverlayBackgroundColor -> '#33000000'.
        #status -> ''.
        #navigateTo -> ''.
        #isPopupOpen -> false.
        #popupKind -> ''.
        #popupTitle -> ''.
        #popupBody -> ''.
        #allowOutsideDismiss -> true.
        #popupWide -> false.
        #popupEntry -> ''.
        #popupProgress -> 0.
        #popupUpdateCount -> 3.
        #popupUpdateIndex -> 0.
        #collectionItems -> #( 'Welcome, Program.' 'Initiating lightcycle…' 'End of line.' ).
        #selectedCollectionItem -> ''.
        #modalNavOpen -> false.
        #themeMode -> 'System'.
        #popupChrome -> '#FFFFFF'.
        #complexOverlayIndex -> 0.
        #xamlBindingTitle -> 'Xaml Binding Popup'.
        #xamlBindingMessage -> 'This popup''s XAML sets a view model as its BindingContext and binds the title and this message to it.'.
        #isAlertOpen -> false.
        #alertTitle -> ''.
        #alertBody -> ''.
        #drillModel -> nil
    }
]



PopupsPageApp >> openKind: kind title: title body: body outside: outside model: model [
    <protocol: 'mvu-lifecycle'>
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupKind putImmutable: kind.
    next := next at: #popupTitle putImmutable: title.
    next := next at: #popupBody putImmutable: body.
    next := next at: #allowOutsideDismiss putImmutable: outside.
    next := next at: #popupWide putImmutable: false.
    next := next at: #popupEntry putImmutable: ''.
    next := next at: #selectedCollectionItem putImmutable: ''.
    next := next at: #popupProgress putImmutable: 0.
    next := next at: #popupUpdateIndex putImmutable: 0.
    next := next at: #pageOverlayBackgroundColor putImmutable: '#33000000'.
    ^ next at: #status putImmutable: title
]



PopupsPageApp >> sampleDelay: ms key: key msg: inner [
    <protocol: 'mvu-lifecycle'>
    "AppShell forwards timed msgs through #sampleMsg. A bare symbol never reaches this page."
    ^ Cmd delay: ms key: key msg: #{
        #type -> #sampleMsg.
        #msg -> inner
    }
]



PopupsPageApp >> showReturnResultAlert: result model: model [
    <protocol: 'mvu-lifecycle'>
    "MAUI HandleReturnResultPopupButtonClicked: DisplayAlert after ShowPopupAsync returns."
    | next body |
    body := 'Result: ' , (result asString).
    next := model at: #isAlertOpen putImmutable: true.
    next := next at: #alertTitle putImmutable: 'Popup Result Returned'.
    next := next at: #alertBody putImmutable: body.
    ^ next at: #status putImmutable: ('Popup Result Returned — ' , body)
]



PopupsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        "sampleDelay always wraps as #sampleMsg for AppShell. When Live launches
         this page as the root MVU app, unwrap here or the tick never arrives.
         While a drill-in page is open, forward ticks into #drillModel."
        #sampleMsg -> [
            | nav |
            nav := ((model at: #navigateTo) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #navigateTo) asString ].
            (nav size > 0) ifTrue: [ self forwardDrillMsg: (msg at: #msg) model: model ] ifFalse: [ self update: (msg at: #msg) model: model ]
        ].
        #closePopup -> [
            (model at: #isPopupOpen putImmutable: false) at: #status putImmutable: 'Popup closed'
        ].
        #closePopupOutside -> [
            | kind next |
            kind := (model at: #popupKind) asString.
            next := model at: #isPopupOpen putImmutable: false.
            (kind = 'returnResult') ifTrue: [
                ^ self showReturnResultAlert: 'Closed without the CLOSE button' model: next
            ].
            (kind = 'collection') ifTrue: [ ^ next at: #status putImmutable: 'Popup closed' ].
            next at: #status putImmutable: 'Popup closed'
        ].
        #closeReturnResult -> [
            | next |
            "MAUI: CloseAsync('Close button tapped') then DisplayAlert('Popup Result Returned', …)."
            next := model at: #isPopupOpen putImmutable: false.
            self showReturnResultAlert: 'Close button tapped' model: next
        ].
        #closeAlert -> [
            (model at: #isAlertOpen putImmutable: false) at: #status putImmutable: (model at: #alertBody)
        ].
        #closeCollectionResult -> [
            | sel next |
            sel := (model at: #selectedCollectionItem) asString.
            next := model at: #isPopupOpen putImmutable: false.
            (sel isEmpty) ifTrue: [ ^ next at: #status putImmutable: 'Popup closed' ].
            next at: #status putImmutable: ('You selected ' , sel)
        ].
        #closeComplexResult -> [
            | text next |
            text := (model at: #popupEntry) asString.
            next := model at: #isPopupOpen putImmutable: false.
            next at: #status putImmutable: ('You entered ' , text)
        ].
        #togglePopupSize -> [
            model at: #popupWide putImmutable: (((model at: #popupWide) == true) not)
        ].
        #setPopupEntry -> [ model at: #popupEntry putImmutable: (msg at: #value) ].
        #selectCollectionItem -> [ model at: #selectedCollectionItem putImmutable: (msg at: #value) ].
        #openedEventTick -> [
            | next kind |
            ((model at: #isPopupOpen) == true) ifFalse: [ ^ model ].
            kind := (model at: #popupKind) asString.
            (kind = 'openedEvent') ifFalse: [ ^ model ].
            next := model at: #popupTitle putImmutable: 'Opened Event Popup'.
            next := next at: #popupBody putImmutable: 'The content of this popup was updated after the popup was rendered'.
            next at: #status putImmutable: 'Opened Event Popup'
        ].
        #tickUpdatingPopup -> [
            | next idx total |
            ((model at: #isPopupOpen) == true) ifFalse: [ ^ model ].
            (((model at: #popupKind) asString) = 'updating') ifFalse: [ ^ model ].
            total := (model at: #popupUpdateCount) asNumber asInteger.
            idx := ((model at: #popupUpdateIndex) asNumber asInteger) + 1.
            (idx > total) ifTrue: [
                next := model at: #popupProgress putImmutable: 1.
                next := next at: #popupBody putImmutable: (('Completed ' , (total asString)) , ' updates').
                ^ next
            ].
            next := model at: #popupUpdateIndex putImmutable: idx.
            next := next at: #popupProgress putImmutable: (idx / (total + 1)).
            next := next at: #popupBody putImmutable: ((('Updating ' , (idx asString)) , ' of ') , (total asString)).
            next withCmd: (self sampleDelay: 1000 key: #updatingTick msg: #tickUpdatingPopup)
        ].
        #tickComplexOverlay -> [
            | next colors idx color |
            ((model at: #isPopupOpen) == true) ifFalse: [ ^ model ].
            (((model at: #popupKind) asString) = 'complex') ifFalse: [ ^ model ].
            colors := #(
                '#33FFA500'
                '#33800080'
                '#330080FF'
                '#3300AA00'
                '#33FF4444'
                '#330000AA'
            ).
            idx := ((model at: #complexOverlayIndex) asNumber asInteger) + 1.
            (idx > (colors size)) ifTrue: [ idx := 1 ].
            color := colors at: idx.
            next := model at: #complexOverlayIndex putImmutable: idx.
            next := next at: #pageOverlayBackgroundColor putImmutable: color.
            next withCmd: (self sampleDelay: 1000 key: #complexOverlay msg: #tickComplexOverlay)
        ].
        #updatingMore -> [
            | next |
            next := model at: #popupUpdateIndex putImmutable: 0.
            next := next at: #popupProgress putImmutable: 0.
            next := next at: #popupBody putImmutable: 'Updating…'.
            next withCmd: (self sampleDelay: 200 key: #updatingTick msg: #tickUpdatingPopup)
        ].
        #setThemeMode -> [
            | mode next bg |
            mode := (msg at: #value) asString.
            bg := mode match: #{
                'Light' -> [ '#FFFFFFFF' ].
                'Dark' -> [ '#FF212121' ].
                #_ -> [ '#FFFAFAFA' ]
            }.
            next := model at: #themeMode putImmutable: mode.
            next at: #popupChrome putImmutable: bg
        ].
        #openModalNav -> [
            | next |
            next := model at: #modalNavOpen putImmutable: true.
            next at: #status putImmutable: 'Modal navigation page'
        ].
        #closeModalNav -> [
            (model at: #modalNavOpen putImmutable: false) at: #status putImmutable: 'Modal page closed'
        ].
        #handleSimplePopupButtonClicked -> [
            self openKind: 'simple' title: 'Simple Popup' body: 'This is a popup where this text is being passed in using IQueryAttributable' outside: true model: model
        ].
        #handleSelfClosingPopupButtonClicked -> [
            | next |
            next := self openKind: 'selfClosing' title: 'Self Closing Popup' body: 'This Popup Will Close Automatically in 2 Seconds' outside: false model: model.
            "MAUI ShowPopup uses the default overlay (black at 0.3), not the 0.2 gallery tint."
            next := next at: #pageOverlayBackgroundColor putImmutable: '#4D000000'.
            next withCmd: (self sampleDelay: 2000 key: #selfClosePopup msg: #closePopup)
        ].
        #handleButtonPopupButtonClicked -> [
            self openKind: 'button' title: 'Button Popup' body: 'This popup is a .NET MAUI view shown on a page above the current page, so you can use any .NET MAUI controls in it.' outside: true model: model
        ].
        #handleMultipleButtonPopupButtonClicked -> [
            self openKind: 'multiple' title: 'Multiple Button Popup' body: 'This popup is a .NET MAUI view shown on a page above the current page, so you can use any .NET MAUI controls in it.' outside: true model: model
        ].
        #handleNoOutsideTapDismissPopupClicked -> [
            self openKind: 'noOutside' title: 'Simple Popup That Cannot Be Dismissed By Tapping Outside of the Popup' body: 'Tapping outside of this popup does not close it, and neither does the Android back button. Tap Close to close it.' outside: false model: model
        ].
        #handleToggleSizePopupButtonClicked -> [
            self openKind: 'toggleSize' title: 'Toggle Size Popup' body: 'Tap Toggle Size to make this popup larger or smaller.' outside: true model: model
        ].
        #handleTransparentPopupButtonClicked -> [
            self openKind: 'transparent' title: 'Transparent Popup' body: 'The background should be transparent' outside: true model: model
        ].
        #handleOpenedEventSimplePopupButtonClicked -> [
            | next |
            "MAUI OpenedEventSimplePopup: show, then Opened → Delay 1s → mutate Title/Message."
            next := self openKind: 'openedEvent' title: 'This Title Is About To Change' body: 'This sample changes the title and message one second after the Popup''s Opened event' outside: true model: model.
            next := next at: #pageOverlayBackgroundColor putImmutable: '#4D000000'.
            next withCmd: (self sampleDelay: 1000 key: #openedEvent msg: #openedEventTick)
        ].
        #handleReturnResultPopupButtonClicked -> [
            self openKind: 'returnResult' title: 'Return Result Popup' body: 'This popup returns a value when it is dismissed. The value varies depending if you tap on the CLOSE button or dismiss the popup by tapping outside its bounds.' outside: true model: model
        ].
        #handleXamlBindingPopupPopupButtonClicked -> [
            self openKind: 'xamlBinding' title: '' body: '' outside: true model: model
        ].
        #csharpBindingPopup -> [
            self openKind: 'csharpBinding' title: 'C# Binding Popup' body: 'This message uses a ViewModel binding that was set using IQueryAttributable' outside: true model: model
        ].
        #updatingPopup -> [
            | next |
            next := self openKind: 'updating' title: 'Updating' body: 'Updating…' outside: true model: model.
            next withCmd: (self sampleDelay: 200 key: #updatingTick msg: #tickUpdatingPopup)
        ].
        #showPopupContent -> [
            self openKind: 'content' title: 'Popup Content' body: 'Hello from Popup content.' outside: true model: model
        ].
        #handleModalPopupInCustomNavigationPage -> [ self openModalNavFrom: model ].
        #handlePopupPositionButtonClicked -> [
            self openDrill: 'PopupPosition' status: 'Open PopupPosition' model: model
        ].
        #handlePopupLayoutAlignmentButtonClicked -> [
            self openDrill: 'PopupLayoutAlignment' status: 'Open PopupLayoutAlignment' model: model
        ].
        #handlePopupSizingIssuesButtonClicked -> [
            self openDrill: 'PopupSizingIssues' status: 'Open PopupSizingIssues' model: model
        ].
        #handleShowPopupInAppearingButtonClicked -> [
            self openDrill: 'ShowPopupInOnAppearing' status: 'Open ShowPopupInOnAppearing' model: model
        ].
        #handleStylePopupButtonClicked -> [ self openDrill: 'StylePopup' status: 'Open StylePopup' model: model ].
        #drillMsg -> [ self forwardDrillMsg: (msg at: #msg) model: model ].
        #closeDrill -> [
            | next |
            next := model at: #navigateTo putImmutable: ''.
            next := next at: #drillModel putImmutable: nil.
            next at: #status putImmutable: ''
        ].
        #handleDisappearingPopupClicked -> [
            self openKind: 'disappearing' title: 'OnDisappearing Popup' body: 'This popup is shown from a modal page that observes disappearing.' outside: true model: model
        ].
        #handleComplexPopupClicked -> [
            | next |
            next := self openKind: 'complex' title: 'Complex Popup' body: 'This text will change upon the Opened event firing' outside: true model: model.
            next := next at: #pageOverlayBackgroundColor putImmutable: '#33FFA500'.
            next := next at: #popupBody putImmutable: 'Enter text then tap Return.'.
            next withCmd: (self sampleDelay: 1000 key: #complexOverlay msg: #tickComplexOverlay)
        ].
        #handleCollectionViewPopupClicked -> [
            self openKind: 'collection' title: 'Collection View Popup' body: 'Pick an item then tap Return.' outside: true model: model
        ].
        #handleSoftInputKeyboardPopupClicked -> [
            self openKind: 'softInput' title: 'Keyboard for Entry' body: 'Click here to enter text...' outside: true model: model
        ].
        #handlePopupAppThemeButtonClicked -> [
            | next |
            next := self openKind: 'appTheme' title: 'Theme-aware Popup' body: 'Change the app theme to see the background update while the popup stays open.' outside: true model: model.
            next at: #popupChrome putImmutable: '#FFFAFAFA'
        ].
        #_ -> [ model ]
    }
]



PopupsPageApp >> openModalNavFrom: model [
    <protocol: 'mvu-lifecycle'>
    | next |
    next := model at: #modalNavOpen putImmutable: true.
    next := next at: #isPopupOpen putImmutable: false.
    ^ next at: #status putImmutable: 'Modal navigation page'
]



PopupsPageApp >> drillClassFor: name [
    <protocol: 'ui-views'>
    "Same mapping as AppShellApp classForSample: for popup drill-in pages."
    ^ name asString match: #{
        'PopupPosition' -> [ PopupPositionPageApp ].
        'PopupLayoutAlignment' -> [ PopupLayoutAlignmentPageApp ].
        'PopupSizingIssues' -> [ PopupSizingIssuesPageApp ].
        'ShowPopupInOnAppearing' -> [ ShowPopupInOnAppearingPageApp ].
        'StylePopup' -> [ StylePopupPageApp ].
        #_ -> [ nil ]
    }
]



PopupsPageApp >> openDrill: name status: statusText model: model [
    <protocol: 'mvu-lifecycle'>
    | page next |
    "AppShell consumes #navigateTo. When Live launches PopupsPageApp alone, keep
     #drillModel so view: can host the destination page inline."
    page := self drillClassFor: name.
    next := model at: #status putImmutable: statusText.
    next := next at: #navigateTo putImmutable: name.
    next := next at: #isPopupOpen putImmutable: false.
    (page == nil) ifTrue: [ ^ next at: #drillModel putImmutable: nil ].
    ^ next at: #drillModel putImmutable: (page new init)
]



PopupsPageApp >> forwardDrillMsg: inner model: model [
    <protocol: 'mvu-lifecycle'>
    | dest page res cmd drill next |
    dest := (model at: #navigateTo) asString.
    (dest size = 0) ifTrue: [ ^ model ].
    page := self drillClassFor: dest.
    (page == nil) ifTrue: [ ^ model ].
    res := page new update: inner model: (model at: #drillModel).
    cmd := res cmd.
    drill := (cmd == nil) ifTrue: [ res ] ifFalse: [ res model ].
    next := model at: #drillModel putImmutable: drill.
    (cmd == nil) ifTrue: [ ^ next ].
    ^ next withCmd: cmd
]



PopupsPageApp >> drillView: name model: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | page body |
    page := self drillClassFor: name.
    (page == nil) ifTrue: [
        ^ Label new
            text: ('Unknown drill ' , name);
            color: '#B00020';
            yourself
    ].
    body := page new view: (model at: #drillModel) dispatch: [ :m |
        dispatch value: #{
            #type -> #drillMsg.
            #msg -> m
        }
    ].
    ^ DockPanel new
        backgroundColor: '#FFFFFF';
        add: (HorizontalStack new
            dock: #top;
            padding: 10;
            spacing: 12;
            backgroundColor: '#FFFFFF';
            add: (Button new
                text: 'Back';
                padding: 8;
                cornerRadius: 8;
                backgroundColor: '#F2F2F7';
                foregroundColor: '#1C1C1E';
                onTap: [ dispatch value: #closeDrill ];
                yourself);
            add: (Label new
                text: name;
                alignment: #center;
                fontSize: 17;
                bold;
                color: '#1C1C1E';
                yourself);
            yourself);
        add: body;
        yourself
]



PopupsPageApp >> galleryButton: label msg: msgSymbol dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Button new
        text: label;
        padding: 14;
        cornerRadius: 8;
        backgroundColor: '#512BD4';
        fontSize: 14;
        foregroundColor: '#FFFFFF';
        alignment: #stretch;
        onTap: [ dispatch value: msgSymbol ];
        yourself
]



PopupsPageApp >> popupDivider [
    <protocol: 'ui-views'>
    "MAUI popup BoxView divider: height 1, margin 50,12, color #c3c3c3."
    ^ Card new
        height: 1;
        padding: 0;
        cornerRadius: 0;
        backgroundColor: '#C3C3C3';
        borderThickness: 0;
        margin: '50,12';
        yourself
]



PopupsPageApp >> popupFrame: bg content: content [
    <protocol: 'ui-views'>
    ^ self popupFrame: bg width: nil height: nil content: content
]



PopupsPageApp >> popupFrame: bg width: width height: height content: content [
    <protocol: 'ui-views'>
    "MAUI Popup defaults: content-sized (not stretch), padding 15, radius 20, LightGray stroke, shadow, 30pt margin."
    | card |
    card := Card new
        padding: 15;
        cornerRadius: 20;
        backgroundColor: bg;
        borderColor: '#D3D3D3';
        borderThickness: 2;
        shadowColor: '#000000';
        shadowOpacity: 0.8;
        shadowRadius: 40;
        shadowOffset: '20,20';
        alignment: #center;
        margin: 30;
        add: content;
        yourself.
    (width == nil) ifFalse: [ card width: width ].
    (height == nil) ifFalse: [ card height: height ].
    ^ card
]



PopupsPageApp >> sampleButton: label align: align msg: msgSymbol dispatch: dispatch [
    <protocol: 'ui-views'>
    "Styles.xaml implicit Button: background #1976D2, white text, radius 8, padding 14, font 14."
    ^ Button new
        text: label;
        padding: 14;
        cornerRadius: 8;
        backgroundColor: '#1976D2';
        foregroundColor: '#FFFFFF';
        fontSize: 14;
        alignment: align;
        onTap: [ dispatch value: msgSymbol ];
        yourself
]



PopupsPageApp >> standardSheet: title body: body bg: bg button: buttonLabel msg: msgSymbol dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ self popupFrame: bg content: (VerticalStack new
        spacing: 6;
        add: (Label new
            text: title;
            fontSize: 26;
            bold;
            alignment: #center;
            color: #black;
            yourself);
        add: (self popupDivider);
        add: (Label new
            text: body;
            color: #black;
            yourself);
        add: (self sampleButton: buttonLabel align: #stretch msg: msgSymbol dispatch: dispatch);
        yourself)
]



PopupsPageApp >> popupSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | kind title body wide chrome |
    kind := (model at: #popupKind) asString.
    title := (model at: #popupTitle) asString.
    body := (model at: #popupBody) asString.
    wide := ((model at: #popupWide) == true).
    chrome := (model at: #popupChrome).
    (chrome == nil) ifTrue: [ chrome := '#FFFFFF' ].
    ^ kind match: #{
        'simple' -> [
            self popupFrame: 'MediumPurple' content: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: title;
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (self popupDivider);
                add: (Label new
                    text: body;
                    alignment: #center;
                    color: #black;
                    yourself);
                yourself)
        ].
        'selfClosing' -> [
            "MAUI ShowPopup(Label) uses default Popup chrome: padding 15, radius 20, LightGray stroke 2, drop shadow, text-sized."
            Card new
                padding: 15;
                cornerRadius: 20;
                backgroundColor: '#FFFFFF';
                borderColor: '#D3D3D3';
                borderThickness: 2;
                shadowColor: '#000000';
                shadowOpacity: 0.8;
                shadowRadius: 40;
                shadowOffset: '20,20';
                alignment: #center;
                add: (Label new
                    text: body;
                    color: #black;
                    wrap: false;
                    yourself);
                yourself
        ].
        'button' -> [
            self standardSheet: title body: body bg: 'LightCoral' button: 'OKAY' msg: #closePopup dispatch: dispatch
        ].
        'multiple' -> [
            self popupFrame: '#FFFFFF' content: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: title;
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (self popupDivider);
                add: (Label new
                    text: body;
                    color: #black;
                    yourself);
                add: (HorizontalStack new
                    spacing: 20;
                    alignment: #center;
                    margin: 8;
                    add: (Button new
                        text: 'Cancel';
                        padding: 14;
                        cornerRadius: 8;
                        backgroundColor: '#FFFFFF';
                        borderColor: '#0000FF';
                        borderThickness: 1;
                        foregroundColor: '#0000FF';
                        fontSize: 14;
                        alignment: #center;
                        onTap: [ dispatch value: #closePopup ];
                        yourself);
                    add: (self sampleButton: 'OKAY' align: #center msg: #closePopup dispatch: dispatch);
                    yourself);
                yourself)
        ].
        'noOutside' -> [
            self standardSheet: title body: body bg: '#FFFFFF' button: 'Close' msg: #closePopup dispatch: dispatch
        ].
        'toggleSize' -> [
            self popupFrame: '#FFFFFF' width: (wide ifTrue: [ 375 ] ifFalse: [ 300 ]) height: (wide ifTrue: [ 375 ] ifFalse: [ 300 ]) content: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: title;
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (self popupDivider);
                add: (Label new
                    text: body;
                    color: #black;
                    yourself);
                add: (self sampleButton: 'Toggle Size' align: #stretch msg: #togglePopupSize dispatch: dispatch);
                yourself)
        ].
        'transparent' -> [
            "MAUI TransparentPopup: Transparent fill; default PopupOptions LightGray stroke thickness 2."
            self popupFrame: '#00000000' content: (VerticalStack new
                spacing: 24;
                add: (Label new
                    text: body;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Spacer new
                    height: 40;
                    yourself);
                add: (self sampleButton: 'Close' align: #stretch msg: #closePopup dispatch: dispatch);
                yourself)
        ].
        'openedEvent' -> [
            "MAUI OpenedEventSimplePopup + PopupOptions:
             White fill, RoundRectangle radius 20, StrokeThickness 20, Stroke Colors.Blue,
             default Margin 30 / Padding 15 / Center, PopupLayout padding 5 on Mac Catalyst.
             Fixed width so wrapped body text stays on-screen (MAUI wraps within the popup)."
            Card new
                width: 360;
                padding: 20;
                cornerRadius: 20;
                backgroundColor: '#FFFFFF';
                borderColor: '#0000FF';
                borderThickness: 20;
                shadowColor: '#000000';
                shadowOpacity: 0.8;
                shadowRadius: 40;
                shadowOffset: '20,20';
                alignment: #center;
                margin: 30;
                add: (VerticalStack new
                    spacing: 6;
                    add: (Label new
                        text: title;
                        fontSize: 26;
                        bold;
                        alignment: #center;
                        color: #black;
                        yourself);
                    add: (self popupDivider);
                    add: (Label new
                        text: body;
                        alignment: #start;
                        color: #black;
                        yourself);
                    yourself);
                yourself
        ].
        'returnResult' -> [
            self standardSheet: title body: body bg: '#FFFFFF' button: 'CLOSE' msg: #closeReturnResult dispatch: dispatch
        ].
        'xamlBinding' -> [
            self popupFrame: '#FFFFFF' content: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: (model at: #xamlBindingTitle);
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (self popupDivider);
                add: (Label new
                    text: (model at: #xamlBindingMessage);
                    alignment: #center;
                    color: #black;
                    yourself);
                yourself)
        ].
        'csharpBinding' -> [
            self popupFrame: '#FFFFFF' content: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: title;
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (self popupDivider);
                add: (Label new
                    text: body;
                    alignment: #center;
                    color: #black;
                    yourself);
                yourself)
        ].
        'updating' -> [
            "MAUI UpdatingPopup: content-sized VerticalStack, MinimumHeightRequest 350, centered buttons."
            self popupFrame: '#FFFFFF' width: 320 height: 350 content: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: title;
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (self popupDivider);
                add: (Label new
                    text: body;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (ProgressBar new
                    progress: (model at: #popupProgress);
                    height: 8;
                    foregroundColor: '#1976D2';
                    yourself);
                add: (self sampleButton: 'Load Another Popup' align: #center msg: #updatingMore dispatch: dispatch);
                add: (self sampleButton: 'Finish' align: #center msg: #closePopup dispatch: dispatch);
                yourself)
        ].
        'content' -> [
            self popupFrame: '#FFFFFF' content: (Label new
                text: body;
                alignment: #center;
                color: #black;
                margin: 20;
                yourself)
        ].
        'disappearing' -> [
            self standardSheet: title body: body bg: '#FFFFFF' button: 'Close' msg: #closePopup dispatch: dispatch
        ].
        'complex' -> [
            self popupFrame: '#FFFFFF' content: (VerticalStack new
                spacing: 12;
                add: (Label new
                    text: title;
                    fontSize: 24;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Label new
                    text: body;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (TextField new
                    text: ((model at: #popupEntry) asString);
                    placeholder: 'Enter text here then click Return';
                    backgroundColor: '#FAFAFA';
                    foregroundColor: '#000000';
                    onChange: [ :v |
                        dispatch value: #{
                            #type -> #setPopupEntry.
                            #value -> v
                        }
                    ];
                    yourself);
                add: (self sampleButton: 'Return' align: #stretch msg: #closeComplexResult dispatch: dispatch);
                yourself)
        ].
        'collection' -> [
            self popupFrame: '#FFFFFF' content: (VerticalStack new
                spacing: 8;
                add: (Label new
                    text: title;
                    fontSize: 24;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (VerticalStack new
                    spacing: 4;
                    add: (self collectionRow: 'Welcome, Program.' model: model dispatch: dispatch);
                    add: (self collectionRow: 'Initiating lightcycle…' model: model dispatch: dispatch);
                    add: (self collectionRow: 'End of line.' model: model dispatch: dispatch);
                    yourself);
                add: (self sampleButton: 'Return' align: #stretch msg: #closeCollectionResult dispatch: dispatch);
                yourself)
        ].
        'softInput' -> [
            self popupFrame: '#FFFFFF' content: (VerticalStack new
                spacing: 12;
                add: (Label new
                    text: title;
                    fontSize: 18;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (TextField new
                    text: ((model at: #popupEntry) asString);
                    placeholder: body;
                    backgroundColor: '#FAFAFA';
                    foregroundColor: '#000000';
                    onChange: [ :v |
                        dispatch value: #{
                            #type -> #setPopupEntry.
                            #value -> v
                        }
                    ];
                    yourself);
                add: (self sampleButton: 'Close' align: #stretch msg: #closePopup dispatch: dispatch);
                yourself)
        ].
        'appTheme' -> [
            self popupFrame: chrome width: 280 height: nil content: (VerticalStack new
                spacing: 12;
                add: (Label new
                    text: title;
                    fontSize: 26;
                    bold;
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Label new
                    text: body;
                    color: #black;
                    yourself);
                add: (Button new
                    text: 'Light';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#EEEEEE';
                    foregroundColor: '#000000';
                    alignment: #stretch;
                    onTap: [
                        dispatch value: #{
                            #type -> #setThemeMode.
                            #value -> 'Light'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Dark';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#424242';
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    onTap: [
                        dispatch value: #{
                            #type -> #setThemeMode.
                            #value -> 'Dark'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Use System Theme';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#BDBDBD';
                    foregroundColor: '#000000';
                    alignment: #stretch;
                    onTap: [
                        dispatch value: #{
                            #type -> #setThemeMode.
                            #value -> 'System'
                        }
                    ];
                    yourself);
                add: (self sampleButton: 'Close' align: #stretch msg: #closePopup dispatch: dispatch);
                yourself)
        ].
        #_ -> [
            self standardSheet: title body: body bg: '#FFFFFF' button: 'OK' msg: #closePopup dispatch: dispatch
        ]
    }
]



PopupsPageApp >> collectionRow: name model: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | selected |
    selected := (((model at: #selectedCollectionItem) asString) = name).
    ^ Button new
        text: name;
        padding: 8;
        cornerRadius: 8;
        backgroundColor: (selected ifTrue: [ '#90CAF9' ] ifFalse: [ '#D3D3D3' ]);
        foregroundColor: '#000000';
        alignment: #stretch;
        onTap: [
            dispatch value: #{
                #type -> #selectCollectionItem.
                #value -> name
            }
        ];
        yourself
]



PopupsPageApp >> modalNavSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Card new
        width: 320;
        padding: 24;
        cornerRadius: 8;
        backgroundColor: '#FFFFFF';
        borderThickness: 0;
        add: (VerticalStack new
            spacing: 24;
            alignment: #center;
            add: (Label new
                text: 'Custom Navigation Page';
                fontSize: 18;
                bold;
                alignment: #center;
                color: #black;
                yourself);
            add: (Button new
                text: 'Show Popup';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#512BD4';
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleButtonPopupButtonClicked ];
                yourself);
            add: (Button new
                text: 'Back';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#EEEEEE';
                foregroundColor: '#000000';
                alignment: #stretch;
                onTap: [ dispatch value: #closeModalNav ];
                yourself);
            yourself);
        yourself
]



PopupsPageApp >> resultAlertSheet: model dispatch: dispatch [
    <protocol: 'ui-views'>
    "MAUI DisplayAlert('Popup Result Returned', body, 'OK') stand-in."
    ^ Card new
        width: 360;
        padding: 20;
        cornerRadius: 12;
        backgroundColor: '#FFFFFF';
        alignment: #center;
        add: (VerticalStack new
            spacing: 12;
            add: (Label new
                text: ((model at: #alertTitle) asString);
                fontSize: 18;
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #alertBody) asString);
                fontSize: 14;
                color: #black;
                yourself);
            add: (Button new
                text: 'OK';
                padding: 12;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #closeAlert ];
                yourself);
            yourself);
        yourself
]



PopupsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body base nav |
    nav := ((model at: #navigateTo) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #navigateTo) asString ].
    "Standalone Live (entry = PopupsPageApp): host drill pages inline. AppShell clears
     #navigateTo by switching #sample before this view runs."
    (nav size > 0) ifTrue: [ ^ self drillView: nav model: model dispatch: dispatch ].
    body := ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: #black;
                yourself);
            add: (self galleryButton: 'Simple Popup' msg: #handleSimplePopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Self Closing Popup' msg: #handleSelfClosingPopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Button Popup' msg: #handleButtonPopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Multiple Button Popup' msg: #handleMultipleButtonPopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Cannot Be Dismissed By Tapping Outside Popup' msg: #handleNoOutsideTapDismissPopupClicked dispatch: dispatch);
            add: (self galleryButton: 'Toggle Size Popup' msg: #handleToggleSizePopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Transparent Popup' msg: #handleTransparentPopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Opened Event Simple Popup' msg: #handleOpenedEventSimplePopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Handle Return Result Popup' msg: #handleReturnResultPopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'XAML Binding Popup' msg: #handleXamlBindingPopupPopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'C# Binding Popup' msg: #csharpBindingPopup dispatch: dispatch);
            add: (self galleryButton: 'Updating Popup' msg: #updatingPopup dispatch: dispatch);
            add: (self galleryButton: 'Show Popup content' msg: #showPopupContent dispatch: dispatch);
            add: (self galleryButton: 'Show Popup in a Modal Page in a Custom Navigation Page' msg: #handleModalPopupInCustomNavigationPage dispatch: dispatch);
            add: (self galleryButton: 'Custom Positioning Popup' msg: #handlePopupPositionButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Popup Layout Page' msg: #handlePopupLayoutAlignmentButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Popup Sizing Issues Page' msg: #handlePopupSizingIssuesButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Show Popup in OnAppearing' msg: #handleShowPopupInAppearingButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'Popup Style Page' msg: #handleStylePopupButtonClicked dispatch: dispatch);
            add: (self galleryButton: 'OnDisappearing Popup' msg: #handleDisappearingPopupClicked dispatch: dispatch);
            add: (self galleryButton: 'Complex Popup' msg: #handleComplexPopupClicked dispatch: dispatch);
            add: (self galleryButton: 'Collection View Popup' msg: #handleCollectionViewPopupClicked dispatch: dispatch);
            add: (self galleryButton: 'Software Input Keyboard Popup' msg: #handleSoftInputKeyboardPopupClicked dispatch: dispatch);
            add: (self galleryButton: 'Popup App Theme Initialization' msg: #handlePopupAppThemeButtonClicked dispatch: dispatch);
            yourself);
        yourself.
    base := body.
    "Blocks capture a copy of temps — assign via ifTrue:ifFalse: return values, not base := inside."
    base := ((model at: #modalNavOpen) == true) ifTrue: [
        Overlay new
            add: body;
            add: (ModalLayer new
                backgroundColor: '#99000000';
                add: (self modalNavSheet: model dispatch: dispatch);
                yourself);
            yourself
    ] ifFalse: [ body ].
    base := ((model at: #isPopupOpen) == true) ifTrue: [
        | popupLayer |
        popupLayer := ModalLayer new
            backgroundColor: (model at: #pageOverlayBackgroundColor);
            add: (self popupSheet: model dispatch: dispatch);
            yourself.
        ((model at: #allowOutsideDismiss) == true) ifTrue: [ popupLayer onDismiss: [ dispatch value: #closePopupOutside ] ].
        Overlay new
            add: base;
            add: popupLayer;
            yourself
    ] ifFalse: [ base ].
    ^ ((model at: #isAlertOpen) == true) ifTrue: [
        Overlay new
            add: base;
            add: (ModalLayer new
                backgroundColor: '#66000000';
                add: (self resultAlertSheet: model dispatch: dispatch);
                yourself);
            yourself
    ] ifFalse: [ base ]
]



"Migrated from MAUI ShowPopupInOnAppearingPage.xaml + ShowPopupInOnAppearingPageViewModel"
SmalltalkMVUApp subclass: #ShowPopupInOnAppearingPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

ShowPopupInOnAppearingPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #hasPopupBeenShown -> false.
        #isPopupOpen -> false.
        #status -> 'Waiting to show popup once'
    } withCmd: (Cmd delay: 50 key: #appearPopup msg: #showAppearingPopup)
]



ShowPopupInOnAppearingPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #showAppearingPopup -> [
            | next |
            ((model at: #hasPopupBeenShown) == true) ifTrue: [ ^ model ].
            next := model at: #hasPopupBeenShown putImmutable: true.
            next := next at: #isPopupOpen putImmutable: true.
            next at: #status putImmutable: 'Appearing popup shown once'
        ].
        #closePopup -> [
            (model at: #isPopupOpen putImmutable: false) at: #status putImmutable: 'Popup closed (will not re-show)'
        ].
        #_ -> [ model ]
    }
]



ShowPopupInOnAppearingPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body layer |
    body := VerticalStack new
        spacing: 12;
        padding: 12;
        add: (Label new
            text: 'This page demonstrates that we now support showing a popup before the platform is even ready.';
            color: #black;
            yourself);
        add: (Label new
            text: 'Be careful displaying Popup in OnAppearing because OnAppearing will fire again when the Popup is closed.';
            color: #black;
            yourself);
        add: (Label new
            text: 'In this sample, we add hasPopupBeenShown to ensure we only display the Popup once in the OnAppearing method.';
            color: #black;
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            color: #black;
            yourself);
        yourself.
    ((model at: #isPopupOpen) == true) ifFalse: [ ^ body ].
    layer := ModalLayer new
        backgroundColor: '#66000000';
        onDismiss: [ dispatch value: #closePopup ];
        add: (Card new
            padding: 20;
            cornerRadius: 12;
            backgroundColor: '#FFFFFF';
            borderThickness: 0;
            add: (VerticalStack new
                spacing: 12;
                add: (Label new
                    text: 'Shown on appear';
                    alignment: #center;
                    bold;
                    color: #black;
                    yourself);
                add: (Label new
                    text: 'This popup opened once via an appear delay.';
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Button new
                    text: 'Close';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #closePopup ];
                    yourself);
                yourself);
            yourself);
        yourself.
    ^ Overlay new
        add: body;
        add: layer;
        yourself
]



"Migrated from MAUI StylePopupPage.xaml + StylePopupViewModel"
SmalltalkMVUApp subclass: #StylePopupPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

StylePopupPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isPopupOpen -> false.
        #popupTitle -> ''.
        #popupBody -> ''.
        #popupAccent -> '#1976D2'.
        #status -> ''
    }
]



StylePopupPageApp >> openStylePopup: title body: body accent: accent model: model [
    <protocol: 'mvu-lifecycle'>
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupTitle putImmutable: title.
    next := next at: #popupBody putImmutable: body.
    next := next at: #popupAccent putImmutable: accent.
    ^ next at: #status putImmutable: title
]



StylePopupPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #closePopup -> [
            (model at: #isPopupOpen putImmutable: false) at: #status putImmutable: 'Popup closed'
        ].
        #displayImplicitStylePopup -> [
            self openStylePopup: 'Implicit Style' body: 'Styled via implicit Popup Style resource.' accent: '#1565C0' model: model
        ].
        #displayExplicitStylePopup -> [
            self openStylePopup: 'Explicit Style' body: 'Styled via an explicit Style key.' accent: '#2E7D32' model: model
        ].
        #displayDynamicStylePopup -> [
            self openStylePopup: 'Dynamic Style' body: 'Dynamic style applied via MVU accent.' accent: '#6A1B9A' model: model
        ].
        #displayApplyToDerivedTypesPopup -> [
            self openStylePopup: 'ApplyToDerivedTypes' body: 'Style targets derived popup types.' accent: '#00838F' model: model
        ].
        #displayStyleInheritancePopup -> [
            self openStylePopup: 'Style Inheritance' body: 'Inherited style values applied.' accent: '#EF6C00' model: model
        ].
        #displayDynamicStyleInheritancePopup -> [
            self openStylePopup: 'Dynamic Style Inheritance' body: 'Dynamic inherited style values.' accent: '#C62828' model: model
        ].
        #displayStyleClassPopup -> [
            self openStylePopup: 'Style Class' body: 'StyleClass applied to popup chrome.' accent: '#455A64' model: model
        ].
        #_ -> [ model ]
    }
]



StylePopupPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | body layer |
    body := ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            spacing: 5;
            padding: 12;
            add: (Label new
                text: 'This sample demonstrates various ways of using applying a Style to a Popup';
                alignment: #center;
                color: #black;
                yourself);
            add: (Button new
                text: 'Implicit Style';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayImplicitStylePopup ];
                yourself);
            add: (Button new
                text: 'Explicit Style';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayExplicitStylePopup ];
                yourself);
            add: (Button new
                text: 'Dynamic Style';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayDynamicStylePopup ];
                yourself);
            add: (Button new
                text: 'ApplyToDerivedTypes';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayApplyToDerivedTypesPopup ];
                yourself);
            add: (Button new
                text: 'Style Inheritance';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayStyleInheritancePopup ];
                yourself);
            add: (Button new
                text: 'Dynamic Style Inheritance';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayDynamicStyleInheritancePopup ];
                yourself);
            add: (Button new
                text: 'Style Class';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #displayStyleClassPopup ];
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: #black;
                yourself);
            yourself);
        yourself.
    ((model at: #isPopupOpen) == true) ifFalse: [ ^ body ].
    layer := ModalLayer new
        backgroundColor: '#66000000';
        onDismiss: [ dispatch value: #closePopup ];
        add: (Card new
            padding: 20;
            cornerRadius: 12;
            backgroundColor: '#FFFFFF';
            borderColor: (model at: #popupAccent);
            borderThickness: 3;
            add: (VerticalStack new
                spacing: 12;
                add: (Label new
                    text: ((model at: #popupTitle) asString);
                    alignment: #center;
                    bold;
                    color: (model at: #popupAccent);
                    yourself);
                add: (Label new
                    text: ((model at: #popupBody) asString);
                    alignment: #center;
                    color: #black;
                    yourself);
                add: (Button new
                    text: 'OK';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: (model at: #popupAccent);
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #closePopup ];
                    yourself);
                yourself);
            yourself);
        yourself.
    ^ Overlay new
        add: body;
        add: layer;
        yourself
]



"Migrated from MAUI RatingViewShowcasePage.xaml + RatingViewShowcaseViewModel"
SmalltalkMVUApp subclass: #RatingViewShowcasePageApp
    instanceVariableNames: ''
    classVariableNames: ''.

RatingViewShowcasePageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #stepperValueMaximumRatings -> 5.
        #reviewSummaryAverage -> 0.0.
        #ratingViewShapePadding -> ''.
        #reviewSummaryCount -> 0.
        #userRating -> 0.
        #status -> ''
    }
]



RatingViewShowcasePageApp >> ratingStars: value [
    <protocol: 'ui-views'>
    | n filled empty |
    n := value asNumber asInteger.
    (n < 0) ifTrue: [ n := 0 ].
    (n > 5) ifTrue: [ n := 5 ].
    filled := #(
        ''
        '★'
        '★★'
        '★★★'
        '★★★★'
        '★★★★★'
    ) at: (n + 1).
    empty := #(
        '☆☆☆☆☆'
        '☆☆☆☆'
        '☆☆☆'
        '☆☆'
        '☆'
        ''
    ) at: (n + 1).
    ^ filled , empty
]



RatingViewShowcasePageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setUserRating -> [
            | next rating count avg |
            rating := (msg at: #value) asNumber.
            count := ((model at: #reviewSummaryCount) asNumber) + 1.
            avg := ((((model at: #reviewSummaryAverage) asNumber) * (count - 1)) + rating) / count.
            next := model at: #userRating putImmutable: rating.
            next := next at: #reviewSummaryCount putImmutable: count.
            next := next at: #reviewSummaryAverage putImmutable: avg.
            next at: #status putImmutable: ('Rated ' , (rating asString))
        ].
        #_ -> [ model ]
    }
]



RatingViewShowcasePageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            padding: 0;
            spacing: 12;
            add: (Spacer new
                height: 1;
                yourself);
            add: (Label new
                text: 'User add review and show Review summary';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (VerticalStack new
                spacing: 8;
                add: (Label new
                    text: '.NET MAUI Community Toolkit';
                    fontSize: 12;
                    color: #black;
                    yourself);
                add: (Label new
                    text: (('Reviews: ' , ((model at: #reviewSummaryCount) asString)) , ' | Average');
                    color: #black;
                    yourself);
                add: (HorizontalStack new
                    spacing: 8;
                    add: (Label new
                        text: (self ratingStars: (model at: #reviewSummaryAverage));
                        alignment: #center;
                        fontSize: 18;
                        color: '#F9A825';
                        yourself);
                    add: (Label new
                        text: ((model at: #reviewSummaryAverage) asString);
                        alignment: #center;
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (Label new
                text: 'Provide a rating:';
                alignment: #center;
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                alignment: #center;
                add: (Button new
                    text: '1';
                    onTap: [
                        dispatch value: #{
                            #type -> #setUserRating.
                            #value -> 1
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '2';
                    onTap: [
                        dispatch value: #{
                            #type -> #setUserRating.
                            #value -> 2
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '3';
                    onTap: [
                        dispatch value: #{
                            #type -> #setUserRating.
                            #value -> 3
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '4';
                    onTap: [
                        dispatch value: #{
                            #type -> #setUserRating.
                            #value -> 4
                        }
                    ];
                    yourself);
                add: (Button new
                    text: '5';
                    onTap: [
                        dispatch value: #{
                            #type -> #setUserRating.
                            #value -> 5
                        }
                    ];
                    yourself);
                yourself);
            add: (Label new
                text: (self ratingStars: (model at: #userRating));
                alignment: #center;
                fontSize: 18;
                color: '#F9A825';
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: #black;
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (Label new
                text: 'RatingView styled like a trusted review.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (Label new
                text: 'A trust review 4.5 out of 5 mock-up';
                color: #black;
                yourself);
            add: (Card new
                padding: 10;
                cornerRadius: 10;
                backgroundColor: '{AppThemeBinding Light=White,                                                   Dark={StaticResource Gray950}}';
                add: (VerticalStack new
                    spacing: 10;
                    add: (HorizontalStack new
                        spacing: 8;
                        add: (Card new
                            width: 96;
                            height: 96;
                            cornerRadius: 48;
                            borderColor: #black;
                            backgroundColor: '#E3F2FD';
                            padding: 8;
                            cornerRadius: 48;
                            width: 96;
                            height: 96;
                            backgroundColor: #blue;
                            add: (VerticalStack new
                                spacing: 4;
                                add: (Label new
                                    text: 'Avatar';
                                    alignment: #center;
                                    fontSize: 14;
                                    bold;
                                    color: '#1565C0';
                                    yourself);
                                add: (Label new
                                    text: 'Avatar';
                                    alignment: #center;
                                    fontSize: 10;
                                    color: '#1C1C1E';
                                    yourself);
                                yourself);
                            yourself);
                        add: (Label new
                            text: '★★★★☆';
                            alignment: #center;
                            fontSize: 18;
                            color: '#F9A825';
                            yourself);
                        yourself);
                    add: (Label new
                        text: 'Neytirireviewed.NET MAUI Community Toolkit';
                        color: #black;
                        yourself);
                    add: (Label new
                        text: '"I have used the .NET MAUI Community Toolkit in all of my cross-platform projects.  It''s everything I could want and the community are great…"';
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (Label new
                text: 'A trust review 4.9 out of 5';
                color: #black;
                yourself);
            add: (Label new
                text: '★★★★☆';
                alignment: #center;
                fontSize: 18;
                color: '#F9A825';
                yourself);
            add: (Label new
                text: 'A negative trust review 1 out of 5';
                color: #black;
                yourself);
            add: (Label new
                text: '★★★★☆';
                alignment: #center;
                fontSize: 18;
                color: '#F9A825';
                yourself);
            add: (Label new
                text: 'A positive golden trust review 4.5 out of 5';
                color: #black;
                yourself);
            add: (Label new
                text: '★★★★☆';
                alignment: #center;
                fontSize: 18;
                color: '#F9A825';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (Label new
                text: 'RatingView styled like advice on travel.';
                padding: 4;
                alignment: #center;
                color: '#1C1C1E';
                yourself);
            add: (Spacer new
                height: 1;
                yourself);
            add: (VerticalStack new
                spacing: 8;
                width: 270;
                add: (Card new
                    padding: 0;
                    cornerRadius: 10;
                    add: (VerticalStack new
                        spacing: 8;
                        add: (HorizontalStack new
                            spacing: 8;
                            add: (Image new
                                source: 'dotnet_bot.png';
                                width: 270;
                                height: 270;
                                backgroundColor: 'LightBlue';
                                yourself);
                            add: (Card new
                                cornerRadius: 20;
                                width: 40;
                                height: 40;
                                backgroundColor: #white;
                                add: (Label new
                                    text: '★★★★☆';
                                    alignment: #center;
                                    fontSize: 18;
                                    color: '#F9A825';
                                    yourself);
                                yourself);
                            yourself);
                        yourself);
                    yourself);
                add: (Label new
                    text: '.net MAUI Community Toolkit - 9.0.3';
                    bold;
                    color: #black;
                    yourself);
                add: (HorizontalStack new
                    add: (Label new
                        text: '★★★★☆';
                        alignment: #center;
                        fontSize: 18;
                        color: '#F9A825';
                        yourself);
                    add: (Label new
                        text: '12,732 downloads';
                        padding: 8;
                        alignment: #start;
                        color: #black;
                        yourself);
                    yourself);
                add: (Label new
                    text: 'from £FREE per developer';
                    bold;
                    color: #black;
                    yourself);
                yourself);
            add: (Label new
                text: 'An advice travel rating of 4.5 out of 5';
                color: #black;
                yourself);
            add: (Label new
                text: '★★★★☆';
                alignment: #center;
                fontSize: 18;
                color: '#F9A825';
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI RatingViewsPage.xaml + RatingViewsViewModel"
SmalltalkMVUApp subclass: #RatingViewsPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

RatingViewsPageApp >> init [
    ^ #{
        #status -> ''.
        #navigateTo -> ''
    }
]



RatingViewsPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #handleRatingViewCsharpButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open RatingViewXaml'.
            next at: #navigateTo putImmutable: 'RatingViewXaml'
        ].
        #handleRatingViewShowcaseButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open RatingViewShowcase'.
            next at: #navigateTo putImmutable: 'RatingViewShowcase'
        ].
        #handleRatingViewXamlButtonClicked -> [
            | next |
            next := model at: #status putImmutable: 'Open RatingViewXaml'.
            next at: #navigateTo putImmutable: 'RatingViewXaml'
        ].
        #_ -> [ model ]
    }
]



RatingViewsPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            spacing: 12;
            add: (Button new
                text: 'RatingView C# Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleRatingViewCsharpButtonClicked ];
                yourself);
            add: (Button new
                text: 'RatingView Showcase Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleRatingViewShowcaseButtonClicked ];
                yourself);
            add: (Button new
                text: 'RatingView XAML Page';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #handleRatingViewXamlButtonClicked ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI RatingViewXamlPage.xaml + RatingViewXamlViewModel"
SmalltalkMVUApp subclass: #RatingViewXamlPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

RatingViewXamlPageApp >> init [
    ^ #{
        #rating -> 3.
        #maximumRatings -> 5.
        #shape -> 'Star'.
        #status -> 'Rating 3 / 5'
    }
]



RatingViewXamlPageApp >> starsFor: rating max: max [
    <protocol: 'ui-views'>
    | n m filled empty fills empties |
    n := rating asNumber asInteger.
    m := max asNumber asInteger.
    (m < 1) ifTrue: [ m := 1 ].
    (m > 10) ifTrue: [ m := 10 ].
    (n < 0) ifTrue: [ n := 0 ].
    (n > m) ifTrue: [ n := m ].
    fills := #(
        ''
        '★'
        '★★'
        '★★★'
        '★★★★'
        '★★★★★'
        '★★★★★★'
        '★★★★★★★'
        '★★★★★★★★'
        '★★★★★★★★★'
        '★★★★★★★★★★'
    ).
    empties := #(
        ''
        '☆'
        '☆☆'
        '☆☆☆'
        '☆☆☆☆'
        '☆☆☆☆☆'
        '☆☆☆☆☆☆'
        '☆☆☆☆☆☆☆'
        '☆☆☆☆☆☆☆☆'
        '☆☆☆☆☆☆☆☆☆'
        '☆☆☆☆☆☆☆☆☆☆'
    ).
    filled := fills at: (n + 1).
    empty := empties at: ((m - n) + 1).
    ^ filled , empty
]



RatingViewXamlPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #incRating -> [
            | next r m |
            m := (model at: #maximumRatings) asNumber asInteger.
            r := ((model at: #rating) asNumber asInteger) + 1.
            (r > m) ifTrue: [ r := m ].
            next := model at: #rating putImmutable: r.
            next at: #status putImmutable: ((('Rating ' , (r asString)) , ' / ') , (m asString))
        ].
        #decRating -> [
            | next r m |
            m := (model at: #maximumRatings) asNumber asInteger.
            r := ((model at: #rating) asNumber asInteger) - 1.
            (r < 0) ifTrue: [ r := 0 ].
            next := model at: #rating putImmutable: r.
            next at: #status putImmutable: ((('Rating ' , (r asString)) , ' / ') , (m asString))
        ].
        #incMax -> [
            | next m |
            m := ((model at: #maximumRatings) asNumber asInteger) + 1.
            (m > 10) ifTrue: [ m := 10 ].
            next := model at: #maximumRatings putImmutable: m.
            next at: #status putImmutable: ('Max ' , (m asString))
        ].
        #decMax -> [
            | next m r |
            m := ((model at: #maximumRatings) asNumber asInteger) - 1.
            (m < 1) ifTrue: [ m := 1 ].
            r := (model at: #rating) asNumber asInteger.
            (r > m) ifTrue: [ r := m ].
            next := model at: #maximumRatings putImmutable: m.
            next := next at: #rating putImmutable: r.
            next at: #status putImmutable: ('Max ' , (m asString))
        ].
        #setShape -> [
            | next shape |
            shape := (msg at: #value) asString.
            next := model at: #shape putImmutable: shape.
            next at: #status putImmutable: ('Shape: ' , shape)
        ].
        #_ -> [ model ]
    }
]



RatingViewXamlPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | rating max shape stars |
    rating := model at: #rating.
    max := model at: #maximumRatings.
    shape := (model at: #shape) asString.
    stars := self starsFor: rating max: max.
    ^ ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            spacing: 12;
            padding: 12;
            add: (Label new
                text: 'Defaults';
                alignment: #center;
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: stars;
                alignment: #center;
                fontSize: 28;
                color: '#F9A825';
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                alignment: #center;
                color: #black;
                yourself);
            add: (Label new
                text: 'Rating';
                alignment: #center;
                fontSize: 20;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: '−';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #decRating ];
                    yourself);
                add: (Label new
                    text: (rating asString);
                    alignment: #center;
                    yourself);
                add: (Button new
                    text: '+';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #incRating ];
                    yourself);
                yourself);
            add: (Label new
                text: 'Maximum Ratings';
                alignment: #center;
                fontSize: 20;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                spacing: 8;
                add: (Button new
                    text: '−';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #decMax ];
                    yourself);
                add: (Label new
                    text: (max asString);
                    alignment: #center;
                    yourself);
                add: (Button new
                    text: '+';
                    padding: 10;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    foregroundColor: '#FFFFFF';
                    onTap: [ dispatch value: #incMax ];
                    yourself);
                yourself);
            add: (Label new
                text: 'Shapes';
                alignment: #center;
                fontSize: 20;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (HorizontalStack new
                spacing: 6;
                add: (Button new
                    text: 'Star';
                    padding: 8;
                    cornerRadius: 8;
                    backgroundColor: ((shape = 'Star') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #setShape.
                            #value -> 'Star'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Heart';
                    padding: 8;
                    cornerRadius: 8;
                    backgroundColor: ((shape = 'Heart') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #setShape.
                            #value -> 'Heart'
                        }
                    ];
                    yourself);
                add: (Button new
                    text: 'Like';
                    padding: 8;
                    cornerRadius: 8;
                    backgroundColor: ((shape = 'Like') ifTrue: [ '#1976D2' ] ifFalse: [ '#90CAF9' ]);
                    foregroundColor: '#FFFFFF';
                    onTap: [
                        dispatch value: #{
                            #type -> #setShape.
                            #value -> 'Like'
                        }
                    ];
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI SemanticOrderViewPage.xaml + SemanticOrderViewPageViewModel"
SmalltalkMVUApp subclass: #SemanticOrderViewPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

SemanticOrderViewPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #order -> #( 'Title' 'Description' 'Action' ).
        #status -> 'Default order'
    }
]



SemanticOrderViewPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #reorder -> [
            | next |
            next := model at: #order putImmutable: #( 'Action' 'Title' 'Description' ).
            next at: #status putImmutable: 'Reordered for accessibility'
        ].
        #resetOrder -> [
            | next |
            next := model at: #order putImmutable: #( 'Title' 'Description' 'Action' ).
            next at: #status putImmutable: 'Default order'
        ].
        #_ -> [ model ]
    }
]



SemanticOrderViewPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | order |
    order := model at: #order.
    ^ VerticalStack new
        spacing: 12;
        padding: 12;
        add: (Label new
            text: 'SemanticOrderView lets you change the accessibility reading order.';
            color: #black;
            yourself);
        add: (Label new
            text: ('1. ' , ((order at: 1) asString));
            color: #black;
            yourself);
        add: (Label new
            text: ('2. ' , ((order at: 2) asString));
            color: #black;
            yourself);
        add: (Label new
            text: ('3. ' , ((order at: 3) asString));
            color: #black;
            yourself);
        add: (Button new
            text: 'Reorder';
            padding: 12;
            cornerRadius: 8;
            backgroundColor: '#1976D2';
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #reorder ];
            yourself);
        add: (Button new
            text: 'Reset';
            padding: 12;
            cornerRadius: 8;
            backgroundColor: '#455A64';
            foregroundColor: '#FFFFFF';
            onTap: [ dispatch value: #resetOrder ];
            yourself);
        add: (Label new
            text: ((model at: #status) asString);
            color: #black;
            yourself);
        yourself
]



"Migrated from MAUI TestAssemblyPage.xaml + TestAssemblyViewModel"
SmalltalkMVUApp subclass: #TestAssemblyPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

TestAssemblyPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #testCases -> #( ).
        #status -> ''.
        #searchQuery -> ''.
        #runFilteredText -> ''
    }
]



TestAssemblyPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setSearchQuery -> [ model at: #searchQuery putImmutable: (msg at: #value) ].
        #runAllTests -> [ model at: #status putImmutable: 'runAllTests done' ].
        #runFilteredTests -> [ model at: #status putImmutable: 'runFilteredTests done' ].
        #navigateToResult -> [ model at: #status putImmutable: 'navigateToResult done' ].
        #_ -> [ model ]
    }
]



TestAssemblyPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 10;
        padding: 20;
        add: (Label new
            text: 'Tests:';
            bold;
            color: #black;
            yourself);
        add: (VerticalStack new
            spacing: 8;
            add: (HorizontalStack new
                spacing: 10;
                add: (TextField new
                    text: ((model at: #searchQuery) asString);
                    backgroundColor: '#FAFAFA';
                    onChange: [ :val |
                        dispatch value: #{
                            #type -> #setSearchQuery.
                            #value -> val
                        }
                    ];
                    placeholder: 'filter';
                    foregroundColor: '#000000';
                    yourself);
                add: (ListView new
                    items: #( );
                    spacing: 4;
                    yourself);
                yourself);
            yourself);
        add: (VerticalStack new
            spacing: 8;
            add: (HorizontalStack new
                spacing: 8;
                add: (ListView new
                    items: (model at: #testCases);
                    spacing: 8;
                    yourself);
                add: (VerticalStack new
                    spacing: 8;
                    add: (VerticalStack new
                        spacing: 20;
                        alignment: #center;
                        add: (Label new
                            text: 'Running...';
                            color: #black;
                            yourself);
                        add: (Label new
                            text: 'Downloading…';
                            alignment: #center;
                            fontSize: 14;
                            color: '{AppThemeBinding Light={StaticResource AccentColor}, Dark={StaticResource White}}';
                            opacity: (((model at: #isBusy) == true) ifTrue: [ 1 ] ifFalse: [ 0 ]);
                            yourself);
                        yourself);
                    yourself);
                yourself);
            yourself);
        add: (HorizontalStack new
            spacing: 5;
            alignment: #center;
            add: (Button new
                text: ((model at: #runFilteredText) asString);
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #runFilteredTests ];
                yourself);
            add: (Button new
                text: 'Run All';
                padding: 14;
                cornerRadius: 8;
                backgroundColor: '#1976D2';
                fontSize: 14;
                foregroundColor: '#FFFFFF';
                alignment: #stretch;
                onTap: [ dispatch value: #runAllTests ];
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI TestResultPage.xaml + TestResultViewModel"

"Migrated from MAUI TestResultPage.xaml + TestResultViewModel"
SmalltalkMVUApp subclass: #TestResultPageApp
    instanceVariableNames: ''
    classVariableNames: ''.

TestResultPageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #testCaseDisplayName -> ''.
        #testCaseMessage -> ''.
        #output -> ''.
        #errorMessage -> ''.
        #errorStackTrace -> ''
    }
]



TestResultPageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{ #_ -> [ model ] }
]



TestResultPageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        alignment: #stretch;
        add: (VerticalStack new
            padding: 20;
            spacing: 10;
            add: (Label new
                text: ((model at: #testCaseDisplayName) asString);
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #testCaseMessage) asString);
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 10;
                cornerRadius: 5;
                add: (VerticalStack new
                    spacing: 5;
                    add: (Label new
                        text: 'Test Output';
                        bold;
                        color: #black;
                        yourself);
                    add: (Label new
                        text: ((model at: #output) asString);
                        color: #black;
                        yourself);
                    yourself);
                yourself);
            add: (Image new yourself);
            add: (Label new
                text: ((model at: #errorMessage) asString);
                bold;
                color: #black;
                yourself);
            add: (Label new
                text: ((model at: #errorStackTrace) asString);
                color: #black;
                yourself);
            add: (HorizontalStack new
                spacing: 5;
                add: (Button new
                    text: 'Copy Message';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    yourself);
                add: (Button new
                    text: 'Copy StackTrace';
                    padding: 14;
                    cornerRadius: 8;
                    backgroundColor: '#1976D2';
                    fontSize: 14;
                    foregroundColor: '#FFFFFF';
                    alignment: #stretch;
                    yourself);
                yourself);
            yourself);
        yourself
]



"Migrated from MAUI EventToCommandBehaviorCulturePage.xaml + EventToCommandBehaviorCulturePageViewModel"

"Migrated from MAUI EventToCommandBehaviorCulturePage.xaml + EventToCommandBehaviorCulturePageViewModel"
SmalltalkMVUApp subclass: #EventToCommandBehaviorCulturePageApp
    instanceVariableNames: ''
    classVariableNames: ''.

EventToCommandBehaviorCulturePageApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #status -> '' }
]



EventToCommandBehaviorCulturePageApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #hoisted -> [ model at: #status putImmutable: 'hoisted' ].
        #_ -> [ model ]
    }
]



EventToCommandBehaviorCulturePageApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ListView new
        items: #( );
        spacing: 8;
        onTap: [ dispatch value: #hoisted ];
        yourself
]



"Migrated from MAUI AppShell.xaml — FlyoutItem routes composed as root Flyout MVU."

"Migrated from MAUI AppShell.xaml — FlyoutItem routes composed as root Flyout MVU."
SmalltalkMVUApp subclass: #AppShellApp
    instanceVariableNames: ''
    classVariableNames: ''.

AppShellApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isFlyoutOpen -> false.
        #route -> 'Welcome'.
        #sample -> ''.
        #sampleModel -> nil.
        #menuItems -> #(
            'Welcome'
            'Alerts'
            'Behaviors'
            'Converters'
            'Essentials'
            'Extensions'
            'ImageSources'
            'Layouts'
            'Platform-Specific'
            'Views'
        )
    }
]



AppShellApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #todoGap -> [ model ].
        #toggleFlyout -> [
            model at: #isFlyoutOpen putImmutable: ((model at: #isFlyoutOpen) ifTrue: [ false ] ifFalse: [ true ])
        ].
        #closeFlyout -> [ model at: #isFlyoutOpen putImmutable: false ].
        #selectMenuItem -> [
            | next route |
            route := (msg at: #value) asString.
            FlyoutChrome applyStatusBarForRoute: route.
            next := model.
            next := next at: #route putImmutable: route.
            next := next at: #sample putImmutable: ''.
            next := next at: #sampleModel putImmutable: nil.
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #selectSample -> [
            | next name page initModel |
            name := (msg at: #value) asString.
            page := self classForSample: name.
            (page == nil) ifTrue: [ ^ model ].
            initModel := page new init.
            next := model.
            next := next at: #sample putImmutable: name.
            next := next at: #sampleModel putImmutable: initModel.
            next
        ].
        #backToSection -> [
            | next |
            next := model at: #sample putImmutable: ''.
            next at: #sampleModel putImmutable: nil
        ].
        #sampleMsg -> [ self forwardSampleMsg: (msg at: #msg) model: model ].
        #_ -> [ model ]
    }
]



AppShellApp >> forwardSampleMsg: inner model: model [
    <protocol: 'mvu-lifecycle'>
    | page res sampleModel cmd next nav dest initModel |
    page := self classForSample: (model at: #sample).
    (page == nil) ifTrue: [ ^ model ].
    res := page new update: inner model: (model at: #sampleModel).
    cmd := res cmd.
    sampleModel := (cmd == nil) ifTrue: [ res ] ifFalse: [ res model ].
    nav := sampleModel at: #navigateTo.
    (((nav == nil) ifTrue: [ '' ] ifFalse: [ nav asString ]) size > 0) ifTrue: [
        dest := nav asString.
        page := self classForSample: dest.
        (page == nil) ifTrue: [
            next := model at: #sampleModel putImmutable: (sampleModel at: #navigateTo putImmutable: '').
            (cmd == nil) ifTrue: [ ^ next ].
            ^ next withCmd: cmd
        ].
        initModel := page new init.
        next := model.
        next := next at: #sample putImmutable: dest.
        next := next at: #sampleModel putImmutable: initModel.
        ^ next
    ].
    next := model at: #sampleModel putImmutable: sampleModel.
    (cmd == nil) ifTrue: [ ^ next ].
    ^ next withCmd: cmd
]



AppShellApp >> samplesForSection: section [
    <protocol: 'ui-views'>
    ^ section asString match: #{
        'Welcome' -> [ #( ) ].
        'Alerts' -> [ #( 'Snackbar' 'Toast' ) ].
        'Behaviors' -> [
            #(
                'AnimationBehavior'
                'CharactersValidationBehavior'
                'EmailValidationBehavior'
                'EventToCommandBehavior'
                'EventToCommandBehaviorCulture'
                'IconTintColorBehavior'
                'MaskedBehavior'
                'MaxLengthReachedBehavior'
                'MultiValidationBehavior'
                'NumericValidationBehavior'
                'ProgressBarAnimationBehavior'
                'RequiredStringValidationBehavior'
                'SelectAllTextBehavior'
                'SetFocusOnEntryCompletedBehavior'
                'StatusBarBehavior'
                'TextValidationBehavior'
                'TouchBehavior'
                'TouchBehavior in CollectionView'
                'UriValidationBehavior'
                'UserStoppedTypingBehavior'
            )
        ].
        'Converters' -> [
            #(
                'BoolToObjectConverter'
                'ByteArrayToImageSourceConverter'
                'ColorsConverter'
                'CompareConverter'
                'DateTimeOffsetConverter'
                'DoubleToIntConverter'
                'EnumToBoolConverter'
                'EnumToIntConverter'
                'ImageResourceConverter'
                'IndexToArrayItemConverter'
                'IntToBoolConverter'
                'InvertedBoolConverter'
                'IsEqualConverter'
                'IsListNotNullOrEmptyConverter'
                'IsListNullOrEmptyConverter'
                'IsNotEqualConverter'
                'IsNotNullConverter'
                'IsNullConverter'
                'IsStringNotNullOrEmptyConverter'
                'IsStringNotNullOrWhiteSpaceConverter'
                'IsStringNullOrEmptyConverter'
                'IsStringNullOrWhiteSpaceConverter'
                'ItemTappedEventArgsConverter'
                'ListToStringConverter'
                'MathExpressionConverter'
                'MultiConverter'
                'MultiMathExpressionConverter'
                'SelectedItemEventArgsConverter'
                'StateToBooleanConverter'
                'StringToListConverter'
                'TextCaseConverter'
                'VariableMultiValueConverter'
            )
        ].
        'Essentials' -> [
            #(
                'AppTheme'
                'FileSaver'
                'FolderPicker'
                'OfflineSpeechToText'
                'SpeechToText'
            )
        ].
        'Extensions' -> [ #( 'ColorAnimationExtensions' 'KeyboardExtensions' ) ].
        'ImageSources' -> [ #( 'GravatarImageSource' ) ].
        "Titles match MAUI LayoutsGalleryPage (…Page suffix) so gallery taps resolve."
        'Layouts' -> [
            #(
                'DockLayoutPage'
                'StateContainerPage'
                'UniformItemsLayoutPage'
                'LazyView'
                'SemanticOrderView'
            )
        ].
        'Platform-Specific' -> [ #( 'Badge' 'NavigationBar' 'OverflowingTitleView' ) ].
        'Views' -> [
            #(
                'AvatarViews'
                'AvatarViewBindableProperties'
                'AvatarViewBorders'
                'AvatarViewColors'
                'AvatarViewDayOfWeek'
                'AvatarViewGestures'
                'AvatarViewImages'
                'AvatarViewKeyboard'
                'AvatarViewRating'
                'AvatarViewShadows'
                'AvatarViewShapes'
                'AvatarViewSizes'
                'CameraView'
                'DrawingView'
                'Expander'
                'ImageView'
                'MediaElement'
                'MediaElementCarouselView'
                'MediaElementCollectionView'
                'MediaElementFromStream'
                'MediaElements'
                'RatingViews'
                'RatingViewShowcase'
                'RatingViewXaml'
                'Popups'
                'PopupLayoutAlignment'
                'PopupPosition'
                'PopupSizingIssues'
                'ShowPopupInOnAppearing'
                'StylePopup'
            )
        ].
        #_ -> [ #( ) ]
    }
]



AppShellApp >> classForSample: sample [
    <protocol: 'ui-views'>
    ^ sample asString match: #{
        'Snackbar' -> [ SnackbarPageApp ].
        'Toast' -> [ ToastPageApp ].
        'AnimationBehavior' -> [ AnimationBehaviorPageApp ].
        'CharactersValidationBehavior' -> [ CharactersValidationBehaviorPageApp ].
        'EmailValidationBehavior' -> [ EmailValidationBehaviorPageApp ].
        'EventToCommandBehavior' -> [ EventToCommandBehaviorPageApp ].
        'EventToCommandBehaviorCulture' -> [ EventToCommandBehaviorCulturePageApp ].
        'IconTintColorBehavior' -> [ IconTintColorBehaviorPageApp ].
        'MaskedBehavior' -> [ MaskedBehaviorPageApp ].
        'MaxLengthReachedBehavior' -> [ MaxLengthReachedBehaviorPageApp ].
        'MultiValidationBehavior' -> [ MultiValidationBehaviorPageApp ].
        'NumericValidationBehavior' -> [ NumericValidationBehaviorPageApp ].
        'ProgressBarAnimationBehavior' -> [ ProgressBarAnimationBehaviorPageApp ].
        'RequiredStringValidationBehavior' -> [ RequiredStringValidationBehaviorPageApp ].
        'SelectAllTextBehavior' -> [ SelectAllTextBehaviorPageApp ].
        'SetFocusOnEntryCompletedBehavior' -> [ SetFocusOnEntryCompletedBehaviorPageApp ].
        'StatusBarBehavior' -> [ StatusBarBehaviorPageApp ].
        'TextValidationBehavior' -> [ TextValidationBehaviorPageApp ].
        'TouchBehavior' -> [ TouchBehaviorPageApp ].
        'TouchBehavior in CollectionView' -> [ TouchBehaviorCollectionViewMultipleSelectionPageApp ].
        'UriValidationBehavior' -> [ UriValidationBehaviorPageApp ].
        'UserStoppedTypingBehavior' -> [ UserStoppedTypingBehaviorPageApp ].
        'BoolToObjectConverter' -> [ BoolToObjectConverterPageApp ].
        'ByteArrayToImageSourceConverter' -> [ ByteArrayToImageSourceConverterPageApp ].
        'ColorsConverter' -> [ ColorsConverterPageApp ].
        'CompareConverter' -> [ CompareConverterPageApp ].
        'DateTimeOffsetConverter' -> [ DateTimeOffsetConverterPageApp ].
        'DoubleToIntConverter' -> [ DoubleToIntConverterPageApp ].
        'EnumToBoolConverter' -> [ EnumToBoolConverterPageApp ].
        'EnumToIntConverter' -> [ EnumToIntConverterPageApp ].
        'ImageResourceConverter' -> [ ImageResourceConverterPageApp ].
        'IndexToArrayItemConverter' -> [ IndexToArrayItemConverterPageApp ].
        'IntToBoolConverter' -> [ IntToBoolConverterPageApp ].
        'InvertedBoolConverter' -> [ InvertedBoolConverterPageApp ].
        'IsEqualConverter' -> [ IsEqualConverterPageApp ].
        'IsListNotNullOrEmptyConverter' -> [ IsListNotNullOrEmptyConverterPageApp ].
        'IsListNullOrEmptyConverter' -> [ IsListNullOrEmptyConverterPageApp ].
        'IsNotEqualConverter' -> [ IsNotEqualConverterPageApp ].
        'IsNotNullConverter' -> [ IsNotNullConverterPageApp ].
        'IsNullConverter' -> [ IsNullConverterPageApp ].
        'IsStringNotNullOrEmptyConverter' -> [ IsStringNotNullOrEmptyConverterPageApp ].
        'IsStringNotNullOrWhiteSpaceConverter' -> [ IsStringNotNullOrWhiteSpaceConverterPageApp ].
        'IsStringNullOrEmptyConverter' -> [ IsStringNullOrEmptyConverterPageApp ].
        'IsStringNullOrWhiteSpaceConverter' -> [ IsStringNullOrWhiteSpaceConverterPageApp ].
        'ItemTappedEventArgsConverter' -> [ ItemTappedEventArgsConverterPageApp ].
        'ListToStringConverter' -> [ ListToStringConverterPageApp ].
        'MathExpressionConverter' -> [ MathExpressionConverterPageApp ].
        'MultiConverter' -> [ MultiConverterPageApp ].
        'MultiMathExpressionConverter' -> [ MultiMathExpressionConverterPageApp ].
        'SelectedItemEventArgsConverter' -> [ SelectedItemEventArgsConverterPageApp ].
        'StateToBooleanConverter' -> [ StateToBooleanConverterPageApp ].
        'StringToListConverter' -> [ StringToListConverterPageApp ].
        'TextCaseConverter' -> [ TextCaseConverterPageApp ].
        'VariableMultiValueConverter' -> [ VariableMultiValueConverterPageApp ].
        'FileSaver' -> [ FileSaverPageApp ].
        'FolderPicker' -> [ FolderPickerPageApp ].
        'OfflineSpeechToText' -> [ OfflineSpeechToTextPageApp ].
        'SpeechToText' -> [ SpeechToTextPageApp ].
        'ColorAnimationExtensions' -> [ ColorAnimationExtensionsPageApp ].
        'KeyboardExtensions' -> [ KeyboardExtensionsPageApp ].
        'GravatarImageSource' -> [ GravatarImageSourcePageApp ].
        'DockLayout' -> [ DockLayoutPageApp ].
        'DockLayoutPage' -> [ DockLayoutPageApp ].
        'StateContainer' -> [ StateContainerPageApp ].
        'StateContainerPage' -> [ StateContainerPageApp ].
        'UniformItemsLayout' -> [ UniformItemsLayoutPageApp ].
        'UniformItemsLayoutPage' -> [ UniformItemsLayoutPageApp ].
        'Expander' -> [ ExpanderPageApp ].
        'ExpanderCSharp' -> [ ExpanderCSharpPageApp ].
        'LazyView' -> [ LazyViewPageApp ].
        'LazyViewPage' -> [ LazyViewPageApp ].
        'SemanticOrderView' -> [ SemanticOrderViewPageApp ].
        'SemanticOrderViewPage' -> [ SemanticOrderViewPageApp ].
        'AppTheme' -> [ AppThemePageApp ].
        'Badge' -> [ BadgePageApp ].
        'NavigationBar' -> [ NavigationBarPageApp ].
        'OverflowingTitleView' -> [ OverflowingTitleViewPageApp ].
        'AvatarViews' -> [ AvatarViewsPageApp ].
        'AvatarViewBindableProperties' -> [ AvatarViewBindablePropertiesPageApp ].
        'AvatarViewBorders' -> [ AvatarViewBordersPageApp ].
        'AvatarViewColors' -> [ AvatarViewColorsPageApp ].
        'AvatarViewDayOfWeek' -> [ AvatarViewDayOfWeekPageApp ].
        'AvatarViewGestures' -> [ AvatarViewGesturesPageApp ].
        'AvatarViewImages' -> [ AvatarViewImagesPageApp ].
        'AvatarViewKeyboard' -> [ AvatarViewKeyboardPageApp ].
        'AvatarViewRating' -> [ AvatarViewRatingPageApp ].
        'AvatarViewShadows' -> [ AvatarViewShadowsPageApp ].
        'AvatarViewShapes' -> [ AvatarViewShapesPageApp ].
        'AvatarViewSizes' -> [ AvatarViewSizesPageApp ].
        'CameraView' -> [ CameraViewPageApp ].
        'DrawingView' -> [ DrawingViewPageApp ].
        'ImageView' -> [ ImageViewPageApp ].
        'MediaElement' -> [ MediaElementPageApp ].
        'MediaElementCarouselView' -> [ MediaElementCarouselViewPageApp ].
        'MediaElementCollectionView' -> [ MediaElementCollectionViewPageApp ].
        'MediaElementFromStream' -> [ MediaElementFromStreamPageApp ].
        'MediaElements' -> [ MediaElementsPageApp ].
        'RatingViews' -> [ RatingViewsPageApp ].
        'RatingViewShowcase' -> [ RatingViewShowcasePageApp ].
        'RatingViewXaml' -> [ RatingViewXamlPageApp ].
        'Popups' -> [ PopupsPageApp ].
        'PopupLayoutAlignment' -> [ PopupLayoutAlignmentPageApp ].
        'PopupPosition' -> [ PopupPositionPageApp ].
        'PopupSizingIssues' -> [ PopupSizingIssuesPageApp ].
        'ShowPopupInOnAppearing' -> [ ShowPopupInOnAppearingPageApp ].
        'StylePopup' -> [ StylePopupPageApp ].
        #_ -> [ nil ]
    }
]



AppShellApp >> shellRouteForTitle: title [
    <protocol: 'ui-views'>
    ^ title asString match: #{
        'Welcome' -> [ 'WelcomePage' ].
        'Alerts' -> [ 'AlertsGalleryPage' ].
        'Behaviors' -> [ 'BehaviorsGalleryPage' ].
        'Converters' -> [ 'ConvertersGalleryPage' ].
        'Essentials' -> [ 'EssentialsGalleryPage' ].
        'Extensions' -> [ 'ExtensionsGalleryPage' ].
        'ImageSources' -> [ 'ImageSourcesGalleryPage' ].
        'Layouts' -> [ 'LayoutsGalleryPage' ].
        'Platform-Specific' -> [ 'PlatformSpecificGallerypage' ].
        'Views' -> [ 'ViewsGalleryPage' ].
        #_ -> [ title asString ]
    }
]



AppShellApp >> blurbForTitle: title [
    <protocol: 'ui-views'>
    ^ title asString match: #{
        'Welcome' -> [
            'Community Toolkit sample home. Pick a section, then a sample page to compare with MAUI.'
        ].
        'Alerts' -> [ 'Snackbar, Toast, and alert samples.' ].
        'Behaviors' -> [ 'Attached behaviors (animation, event-to-command, status bar, …).' ].
        'Converters' -> [ 'IValueConverter gallery pages.' ].
        'Essentials' -> [ 'Essentials / platform capability samples.' ].
        'Extensions' -> [ 'Markup and service extensions.' ].
        'ImageSources' -> [ 'Gravatar and custom image sources.' ].
        'Layouts' -> [ 'DockLayout, StateLayout, and related layouts.' ].
        'Platform-Specific' -> [ 'Platform-specific page samples.' ].
        'Views' -> [ 'AvatarView, DrawingView, Expander, MediaElement, and other views.' ].
        #_ -> [ 'Gallery section.' ]
    }
]



AppShellApp >> welcomeBody [
    <protocol: 'ui-views'>
    "Mirrors CommunityToolkit.Maui.Sample WelcomePage.cs"
    ^ VerticalStack new
        padding: 12;
        spacing: 12;
        alignment: #center;
        backgroundColor: '#FFFFFF';
        add: (Label new
            text: 'Welcome to the .NET MAUI Community Toolkit';
            fontSize: 32;
            bold;
            alignment: #center;
            color: '#1C1C1E';
            yourself);
        add: (Label new
            text: 'Explore features using the flyout menu in the top left';
            fontSize: 16;
            alignment: #center;
            color: '#1C1C1E';
            yourself);
        yourself
]



AppShellApp >> sampleStatusText: sampleModel [
    <protocol: 'ui-views'>
    | status |
    (sampleModel == nil) ifTrue: [ ^ '' ].
    status := sampleModel at: #status.
    (status == nil) ifTrue: [ ^ '' ].
    ^ status asString
]



AppShellApp >> detailBody: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | route sample page body |
    route := (model at: #route) asString.
    sample := (model at: #sample) asString.
    (sample size > 0) ifTrue: [
        page := self classForSample: sample.
        (page == nil) ifTrue: [
            ^ Label new
                text: ('No PageApp mapped for ' , sample);
                color: '#B00020';
                yourself
        ].
        "Return the sample view directly so nested ScrollViews keep a bounded height
         and can scroll (DockPanel + status footer was clipping Enable cache / sliders)."
        body := page new view: (model at: #sampleModel) dispatch: [ :m |
            dispatch value: #{
                #type -> #sampleMsg.
                #msg -> m
            }
        ].
        ^ body
    ].
    ^ route match: #{
        'Welcome' -> [ self welcomeBody ].
        #_ -> [
            "Header + scrollable sample list (Behaviors, Converters, Views, …)."
            DockPanel new
                backgroundColor: '#FFFFFF';
                add: (VerticalStack new
                    dock: #top;
                    padding: 20;
                    spacing: 12;
                    backgroundColor: '#FFFFFF';
                    add: (Label new
                        text: route;
                        fontSize: 24;
                        bold;
                        color: '#1C1C1E';
                        yourself);
                    add: (Label new
                        text: (self blurbForTitle: route);
                        fontSize: 16;
                        color: '#1C1C1E';
                        yourself);
                    add: (Label new
                        text: 'Samples';
                        bold;
                        fontSize: 15;
                        color: '#1C1C1E';
                        yourself);
                    yourself);
                add: (ListView new
                    items: (self samplesForSection: route);
                    spacing: 8;
                    onSelect: [ :item |
                        dispatch value: #{
                            #type -> #selectSample.
                            #value -> (item asString)
                        }
                    ];
                    yourself);
                yourself
        ]
    }
]



AppShellApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | route sample title |
    route := (model at: #route) asString.
    sample := (model at: #sample) asString.
    title := (sample size > 0) ifTrue: [ sample ] ifFalse: [ route ].
    ^ Flyout new
        isOpen: (model at: #isFlyoutOpen);
        paneWidth: 280;
        onDismiss: [ dispatch value: #closeFlyout ];
        flyout: (DockPanel new
            backgroundColor: '#FFFFFF';
            add: (Label new
                dock: #top;
                text: 'Toolkit Features';
                fontSize: 24;
                bold;
                padding: 16;
                color: '#1C1C1E';
                yourself);
            add: (ListView new
                items: (model at: #menuItems);
                spacing: 8;
                selectedItem: (model at: #route);
                onSelect: [ :item |
                    dispatch value: #{
                        #type -> #selectMenuItem.
                        #value -> (item asString)
                    }
                ];
                yourself);
            yourself);
        detail: (DockPanel new
            backgroundColor: '#FFFFFF';
            add: (HorizontalStack new
                dock: #top;
                padding: 10;
                spacing: 12;
                backgroundColor: '#FFFFFF';
                add: (Button new
                    text: 'Menu';
                    padding: 8;
                    cornerRadius: 8;
                    backgroundColor: '#FFFFFF';
                    alignment: #start;
                    foregroundColor: '#1C1C1E';
                    onTap: [ dispatch value: #toggleFlyout ];
                    yourself);
                add: (((sample size > 0) ifTrue: [
                    Button new
                        text: 'Back';
                        padding: 8;
                        cornerRadius: 8;
                        backgroundColor: '#F2F2F7';
                        foregroundColor: '#1C1C1E';
                        onTap: [ dispatch value: #backToSection ];
                        yourself
                ] ifFalse: [
                    Label new
                        text: '';
                        width: 1;
                        yourself
                ]));
                add: (Label new
                    text: title;
                    alignment: #center;
                    fontSize: 17;
                    bold;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (self detailBody: model dispatch: dispatch);
            yourself);
        yourself
]



"Shared fallback for the migrated flyout status bar. Platform files override this selector."
SmalltalkObject subclass: #FlyoutChrome
    instanceVariableNames: ''
    classVariableNames: ''.

FlyoutChrome class >> applyStatusBarForRoute: route [
    <protocol: 'native-shared'>
    ^ 'status:' , (route asString)
]


