"Migrated from MAUI MainPage.xaml — visual tokens from Resources/Styles/Colors.xaml + Styles.xaml."
"Android: real Play Age Signals via AgeSignalsNative / AgeSignalsPlayBridge."
"Live / desktop: Shared AgeSignalsNative fake VERIFIED (MAUI UseFakeForTesting parity)."

SmalltalkMVUApp subclass: #AgeSignalsApp
    instanceVariableNames: ''
    classVariableNames: ''.

AgeSignalsApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isDarkTheme -> false.
        #status -> ''.
        #platformName -> 'Android'.
        #platformApi -> 'Google Play Age Signals API'.
        #verifying -> false.
        #resultVisible -> false.
        #resultBorderState -> #Normal.
        #statusChipText -> ''.
        #statusChipColor -> '#166534'.
        #statusChipBg -> '#2616A34A'.
        #resultStroke -> '#16A34A'.
        #resultTitle -> ''.
        #resultMessage -> ''.
        #detailVisible -> false.
        #detailMessage -> ''.
        #rangeVisible -> false.
        #minAgeText -> ''.
        #maxAgeText -> ''.
        #methodText -> ''.
        #userStatusVisible -> false.
        #userStatusText -> ''.
        #minimumAge -> 13
    }
]

AgeSignalsApp >> applySignals: payload model: model [
    <protocol: 'mvu-helpers'>
    | next minAge ok declined userStatus rawMin rawMax method error source meets hasRange maxText success |
    minAge := (model at: #minimumAge) asNumber asInteger.
    ok := (payload at: #ok) == true.
    declined := (payload at: #declined) == true.
    userStatus := (payload at: #userStatus) asString.
    rawMin := payload at: #minAge.
    rawMax := payload at: #maxAge.
    method := (payload at: #method) asString.
    error := (payload at: #error) asString.
    source := (payload at: #source) asString.
    hasRange := (rawMin == nil) not.
    meets := hasRange ifTrue: [ (rawMin asNumber asInteger) >= minAge ] ifFalse: [ false ].
    maxText := (rawMax == nil) ifTrue: [ '∞' ] ifFalse: [ rawMax asString ].
    next := model.
    next := next at: #verifying putImmutable: false.
    next := next at: #resultVisible putImmutable: true.
    next := next at: #methodText putImmutable: method.
    next := next at: #status putImmutable: ''.
    success := false.
    (ok == true) ifTrue: [
        (meets == true) ifTrue: [ success := true ].
        (userStatus = 'VERIFIED') ifTrue: [ success := true ]
    ].
    (success == true) ifTrue: [
        next := next at: #resultBorderState putImmutable: #Success.
        next := next at: #statusChipText putImmutable: 'Verified'.
        next := next at: #statusChipColor putImmutable: '#166534'.
        next := next at: #statusChipBg putImmutable: '#2616A34A'.
        next := next at: #resultStroke putImmutable: '#16A34A'.
        next := next at: #resultTitle putImmutable: 'Age verification successful'.
        next := next at: #resultMessage putImmutable: (('The user''s age range meets the minimum age of ' , (minAge asString)) , '.').
        next := next at: #detailVisible putImmutable: false.
        next := next at: #detailMessage putImmutable: ''.
        next := next at: #rangeVisible putImmutable: hasRange.
        next := next at: #minAgeText putImmutable: (hasRange ifTrue: [ rawMin asString ] ifFalse: [ '' ]).
        next := next at: #maxAgeText putImmutable: (hasRange ifTrue: [ maxText ] ifFalse: [ '' ]).
        next := next at: #userStatusVisible putImmutable: (userStatus isEmpty not).
        next := next at: #userStatusText putImmutable: userStatus.
        ^ next
    ].
    (declined == true) ifTrue: [
        next := next at: #resultBorderState putImmutable: #Declined.
        next := next at: #statusChipText putImmutable: 'Declined'.
        next := next at: #statusChipColor putImmutable: '#92400E'.
        next := next at: #statusChipBg putImmutable: '#33F59E0B'.
        next := next at: #resultStroke putImmutable: '#F59E0B'.
        next := next at: #resultTitle putImmutable: 'User declined'.
        next := next at: #resultMessage putImmutable: ((error isEmpty) ifTrue: [ 'User chose not to share age information' ] ifFalse: [ error ]).
        next := next at: #detailVisible putImmutable: false.
        next := next at: #detailMessage putImmutable: ''.
        next := next at: #rangeVisible putImmutable: hasRange.
        next := next at: #minAgeText putImmutable: (hasRange ifTrue: [ rawMin asString ] ifFalse: [ '' ]).
        next := next at: #maxAgeText putImmutable: (hasRange ifTrue: [ maxText ] ifFalse: [ '' ]).
        next := next at: #userStatusVisible putImmutable: (userStatus isEmpty not).
        next := next at: #userStatusText putImmutable: userStatus.
        ^ next
    ].
    next := next at: #resultBorderState putImmutable: #Unavailable.
    next := next at: #statusChipText putImmutable: 'Unavailable'.
    next := next at: #statusChipColor putImmutable: '#5B5670'.
    next := next at: #statusChipBg putImmutable: '#EFEDF6'.
    next := next at: #resultStroke putImmutable: '#948EA8'.
    next := next at: #resultTitle putImmutable: 'Verification unavailable'.
    next := next at: #resultMessage putImmutable: (hasRange ifTrue: [
        ('The platform returned an age range, but it doesn''t meet the minimum age of ' , (minAge asString)) , '.'
    ] ifFalse: [
        'The platform couldn''t return an age range. Check the requirements below, then try again on a supported device.'
    ]).
    next := next at: #detailVisible putImmutable: (error isEmpty not).
    next := next at: #detailMessage putImmutable: error.
    next := next at: #rangeVisible putImmutable: hasRange.
    next := next at: #minAgeText putImmutable: (hasRange ifTrue: [ rawMin asString ] ifFalse: [ '' ]).
    next := next at: #maxAgeText putImmutable: (hasRange ifTrue: [ maxText ] ifFalse: [ '' ]).
    next := next at: #userStatusVisible putImmutable: (userStatus isEmpty not).
    next := next at: #userStatusText putImmutable: userStatus.
    next := next at: #status putImmutable: ((source = 'play') ifTrue: [ 'Play Age Signals (live)' ] ifFalse: [ 'Play Age Signals (fake)' ]).
    ^ next
]

AgeSignalsApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #checkAgeClicked -> [
            | next |
            next := model.
            next := next at: #verifying putImmutable: true.
            next := next at: #resultVisible putImmutable: false.
            next := next at: #status putImmutable: 'Verifying…'.
            next withCmd: (Cmd key: #ageSignals run: [ AgeSignalsNative checkAgeSignals ] onSuccess: [ :payload |
                #{
                    #type -> #ageSignalsResult.
                    #payload -> payload
                }
            ] onError: [ :err |
                #{
                    #type -> #ageSignalsResult.
                    #payload -> #{
                        #ok -> false.
                        #declined -> false.
                        #userStatus -> ''.
                        #minAge -> nil.
                        #maxAge -> nil.
                        #method -> 'GooglePlay'.
                        #error -> (err asString).
                        #source -> 'play'
                    }
                }
            ])
        ].
        #ageSignalsResult -> [ self applySignals: (msg at: #payload) model: model ].
        #_ -> [ model ]
    }
]

AgeSignalsApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | verifying btnText minAgeChip |
    verifying := (model at: #verifying) == true.
    btnText := verifying ifTrue: [ 'Verifying...' ] ifFalse: [ 'Verify age' ].
    minAgeChip := ((model at: #minimumAge) asString) , '+'.
    ^ ScrollView new
        backgroundColor: '#F6F5FA';
        add: (VerticalStack new
            spacing: 16;
            padding: 20;
            "Header — Eyebrow / Title1 / Lead"
            add: (VerticalStack new
                spacing: 6;
                add: (Label new
                    text: 'Age signals';
                    fontSize: 12;
                    bold;
                    color: '#512BD4';
                    yourself);
                add: (Label new
                    text: 'Age verification';
                    fontSize: 28;
                    bold;
                    color: '#17151F';
                    yourself);
                add: (Label new
                    text: 'Ask the platform for the user''s age range, then check it against the minimum age your app needs.';
                    fontSize: 16;
                    color: '#5B5670';
                    yourself);
                yourself);
            "Request card — DemoSurface"
            add: (Card new
                padding: 20;
                cornerRadius: 20;
                backgroundColor: '#FFFFFF';
                borderColor: '#E3E0EC';
                strokeThickness: 1;
                add: (VerticalStack new
                    spacing: 16;
                    add: (HorizontalStack new
                        spacing: 14;
                        add: (Card new
                            width: 64;
                            height: 64;
                            cornerRadius: 18;
                            backgroundColor: '#ECE7FF';
                            add: (Image new
                                source: 'identification_card.png';
                                width: 44;
                                height: 44;
                                yourself);
                            yourself);
                        add: (VerticalStack new
                            spacing: 2;
                            add: (Label new
                                text: 'Platform';
                                fontSize: 13;
                                color: '#5B5670';
                                yourself);
                            add: (Label new
                                text: ((model at: #platformName) asString);
                                fontSize: 17;
                                bold;
                                color: '#17151F';
                                yourself);
                            add: (Label new
                                text: ((model at: #platformApi) asString);
                                fontSize: 13;
                                color: '#5B5670';
                                yourself);
                            yourself);
                        yourself);
                    add: (DockPanel new
                        equalChildren: true;
                        spacing: 8;
                        add: (Label new
                            text: 'Minimum age requested';
                            fontSize: 16;
                            color: '#5B5670';
                            yourself);
                        add: (Card new
                            padding: 10;
                            cornerRadius: 12;
                            backgroundColor: '#ECE7FF';
                            add: (Label new
                                text: minAgeChip;
                                fontSize: 16;
                                bold;
                                color: '#2A1077';
                                yourself);
                            yourself);
                        yourself);
                    add: (Button new
                        text: btnText;
                        padding: 16;
                        cornerRadius: 14;
                        backgroundColor: (verifying ifTrue: [ '#948EA8' ] ifFalse: [ '#512BD4' ]);
                        fontSize: 16;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ verifying ifFalse: [ dispatch value: #checkAgeClicked ] ];
                        yourself);
                    yourself);
                yourself);
            "Result card — Success VisualState"
            add: (((model at: #resultVisible) == true) ifTrue: [
                Card new
                    padding: 20;
                    cornerRadius: 20;
                    backgroundColor: '#FFFFFF';
                    borderColor: ((model at: #resultStroke) asString);
                    strokeThickness: 2;
                    add: (VerticalStack new
                        spacing: 12;
                        add: (Card new
                            padding: 10;
                            cornerRadius: 14;
                            backgroundColor: ((model at: #statusChipBg) asString);
                            add: (HorizontalStack new
                                spacing: 6;
                                add: (Label new
                                    text: '✓';
                                    fontSize: 16;
                                    color: ((model at: #statusChipColor) asString);
                                    yourself);
                                add: (Label new
                                    text: ((model at: #statusChipText) asString);
                                    fontSize: 14;
                                    bold;
                                    color: ((model at: #statusChipColor) asString);
                                    yourself);
                                yourself);
                            yourself);
                        add: (Label new
                            text: ((model at: #resultTitle) asString);
                            fontSize: 22;
                            bold;
                            color: '#17151F';
                            yourself);
                        add: (Label new
                            text: ((model at: #resultMessage) asString);
                            fontSize: 16;
                            color: '#17151F';
                            yourself);
                        add: (((model at: #detailVisible) == true) ifTrue: [
                            Card new
                                padding: 12;
                                cornerRadius: 12;
                                backgroundColor: '#EFEDF6';
                                add: (VerticalStack new
                                    spacing: 4;
                                    add: (Label new
                                        text: 'Platform message';
                                        fontSize: 13;
                                        bold;
                                        color: '#5B5670';
                                        yourself);
                                    add: (Label new
                                        text: ((model at: #detailMessage) asString);
                                        fontSize: 13;
                                        color: '#5B5670';
                                        yourself);
                                    yourself);
                                yourself
                        ] ifFalse: [
                            Label new
                                text: '';
                                fontSize: 1;
                                yourself
                        ]);
                        add: (((model at: #rangeVisible) == true) ifTrue: [
                            VerticalStack new
                                spacing: 10;
                                add: (DockPanel new
                                    equalChildren: true;
                                    spacing: 12;
                                    add: (Card new
                                        padding: 12;
                                        cornerRadius: 16;
                                        backgroundColor: '#EFEDF6';
                                        add: (VerticalStack new
                                            spacing: 2;
                                            add: (Label new
                                                text: 'From';
                                                alignment: #center;
                                                fontSize: 13;
                                                color: '#5B5670';
                                                yourself);
                                            add: (Label new
                                                text: ((model at: #minAgeText) asString);
                                                alignment: #center;
                                                fontSize: 34;
                                                bold;
                                                color: '#17151F';
                                                yourself);
                                            add: (Label new
                                                text: 'years';
                                                alignment: #center;
                                                fontSize: 13;
                                                color: '#5B5670';
                                                yourself);
                                            yourself);
                                        yourself);
                                    add: (Card new
                                        padding: 12;
                                        cornerRadius: 16;
                                        backgroundColor: '#EFEDF6';
                                        add: (VerticalStack new
                                            spacing: 2;
                                            add: (Label new
                                                text: 'To';
                                                alignment: #center;
                                                fontSize: 13;
                                                color: '#5B5670';
                                                yourself);
                                            add: (Label new
                                                text: ((model at: #maxAgeText) asString);
                                                alignment: #center;
                                                fontSize: 34;
                                                bold;
                                                color: '#17151F';
                                                yourself);
                                            add: (Label new
                                                text: 'years';
                                                alignment: #center;
                                                fontSize: 13;
                                                color: '#5B5670';
                                                yourself);
                                            yourself);
                                        yourself);
                                    yourself);
                                add: (DockPanel new
                                    equalChildren: true;
                                    spacing: 8;
                                    add: (Label new
                                        text: 'Verification method';
                                        alignment: #center;
                                        fontSize: 13;
                                        color: '#5B5670';
                                        yourself);
                                    add: (Label new
                                        text: ((model at: #methodText) asString);
                                        alignment: #end;
                                        fontSize: 14;
                                        bold;
                                        color: '#17151F';
                                        yourself);
                                    yourself);
                                add: (((model at: #userStatusVisible) == true) ifTrue: [
                                    DockPanel new
                                        equalChildren: true;
                                        spacing: 8;
                                        add: (Label new
                                            text: 'User status';
                                            alignment: #center;
                                            fontSize: 13;
                                            color: '#5B5670';
                                            yourself);
                                        add: (Label new
                                            text: ((model at: #userStatusText) asString);
                                            alignment: #end;
                                            fontSize: 14;
                                            bold;
                                            color: '#17151F';
                                            yourself);
                                        yourself
                                ] ifFalse: [
                                    Label new
                                        text: '';
                                        fontSize: 1;
                                        yourself
                                ]);
                                yourself
                        ] ifFalse: [
                            Label new
                                text: '';
                                fontSize: 1;
                                yourself
                        ]);
                        yourself);
                    yourself
            ] ifFalse: [
                Label new
                    text: '';
                    fontSize: 1;
                    yourself
            ]);
            "Platform requirements"
            add: (VerticalStack new
                spacing: 10;
                add: (Label new
                    text: 'Platform requirements';
                    padding: 4;
                    fontSize: 13;
                    bold;
                    color: '#5B5670';
                    yourself);
                add: (Card new
                    padding: 14;
                    cornerRadius: 16;
                    backgroundColor: '#EFEDF6';
                    add: (VerticalStack new
                        spacing: 14;
                        add: (HorizontalStack new
                            spacing: 12;
                            add: (Label new
                                text: '🤖';
                                fontSize: 22;
                                color: '#512BD4';
                                yourself);
                            add: (VerticalStack new
                                spacing: 2;
                                add: (Label new
                                    text: 'Android: Play Age Signals API';
                                    fontSize: 14;
                                    bold;
                                    color: '#17151F';
                                    yourself);
                                add: (Label new
                                    text: 'Android 7.0 (API 24) or later with the Play Store, for users in regions where Play shares age signals. This sample returns a test result from FakeAgeSignalsManager until you set UseFakeForTesting to false.';
                                    fontSize: 13;
                                    color: '#5B5670';
                                    yourself);
                                yourself);
                            yourself);
                        add: (HorizontalStack new
                            spacing: 12;
                            add: (Label new
                                text: '🍎';
                                fontSize: 22;
                                color: '#512BD4';
                                yourself);
                            add: (VerticalStack new
                                spacing: 2;
                                add: (Label new
                                    text: 'iOS: Declared Age Range';
                                    fontSize: 14;
                                    bold;
                                    color: '#17151F';
                                    yourself);
                                add: (Label new
                                    text: 'iOS 26 or later on a physical device, with the com.apple.developer.declared-age-range entitlement and an age set through Family Sharing. The Simulator returns an error.';
                                    fontSize: 13;
                                    color: '#5B5670';
                                    yourself);
                                yourself);
                            yourself);
                        add: (HorizontalStack new
                            spacing: 12;
                            add: (Label new
                                text: '🪟';
                                fontSize: 22;
                                color: '#512BD4';
                                yourself);
                            add: (VerticalStack new
                                spacing: 2;
                                add: (Label new
                                    text: 'Windows: Age consent API';
                                    fontSize: 14;
                                    bold;
                                    color: '#17151F';
                                    yourself);
                                add: (Label new
                                    text: 'Windows 11 (build 22000) or later with the userAccountInformation capability. Returns NotEnforced in regions that don''t enforce age consent.';
                                    fontSize: 13;
                                    color: '#5B5670';
                                    yourself);
                                yourself);
                            yourself);
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]
