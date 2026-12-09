"Migrated from MAUI MainPage.xaml + AgeSignalService (Play Age Signals / Declared Age Range)."
"Live / desktop uses FakeAgeSignalsManager-equivalent VERIFIED adult — matches MAUI UseFakeForTesting."
SmalltalkMVUApp subclass: #AgeSignalsApp
    instanceVariableNames: ''
    classVariableNames: ''.

AgeSignalsApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isDarkTheme -> false.
        #status -> 'Ready — tap Verify age'.
        #platformName -> 'This Mac / Live'.
        #verifying -> false.
        #resultVisible -> false.
        #resultBorderState -> #Normal.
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

AgeSignalsApp >> update: msg model: model [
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
        "Button.Clicked → OnCheckAgeClicked — kick off age signals (fake on Live)."
        #checkAgeClicked -> [
            | next |
            next := model.
            next := next at: #verifying putImmutable: true.
            next := next at: #resultVisible putImmutable: false.
            next := next at: #status putImmutable: 'Verifying…'.
            "Short delay so the Verify button can show Verifying… before the result lands."
            next withCmd: (Cmd delay: 120 key: #ageSignals msg: #callSignals)
        ].
        "NuGet:Xamarin.Google.Android.Play.Age.Signals — Live fake = VERIFIED (18+)."
        "Android remigrate may later replace Platforms/*.android.st to call Play Age Signals."
        #callSignals -> [
            | next minAge |
            minAge := (model at: #minimumAge) asNumber asInteger.
            "FakeAgeSignalsManager scenario 1: VERIFIED adult (status 1) — meets any 13+ gate."
            next := model.
            next := next at: #verifying putImmutable: false.
            next := next at: #resultVisible putImmutable: true.
            next := next at: #resultBorderState putImmutable: #Success.
            next := next at: #resultTitle putImmutable: 'Age verification successful'.
            next := next at: #resultMessage putImmutable: ('The user''s age range meets the minimum age of ' , minAge asString , '.').
            next := next at: #detailVisible putImmutable: false.
            next := next at: #detailMessage putImmutable: ''.
            next := next at: #rangeVisible putImmutable: true.
            next := next at: #minAgeText putImmutable: '18'.
            next := next at: #maxAgeText putImmutable: '∞'.
            next := next at: #methodText putImmutable: 'GooglePlay'.
            next := next at: #userStatusVisible putImmutable: true.
            next := next at: #userStatusText putImmutable: 'VERIFIED'.
            next := next at: #status putImmutable: 'Play Age Signals (fake): VERIFIED 18+'.
            next
        ].
        #_ -> [ model ]
    }
]

AgeSignalsApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | verifying btnText |
    verifying := (model at: #verifying) == true.
    btnText := verifying ifTrue: [ 'Verifying...' ] ifFalse: [ 'Verify age' ].
    ^ ScrollView new
        userAppTheme: (((model at: #isDarkTheme) == true) ifTrue: [ #dark ] ifFalse: [ #light ]);
        add: (VerticalStack new
            spacing: 16;
            padding: 20;
            add: (VerticalStack new
                spacing: 6;
                add: (Label new text: 'Age signals'; fontSize: 12; color: '#512BD4'; yourself);
                add: (Label new text: 'Age verification'; fontSize: 28; color: '#1C1C1E'; yourself);
                add: (Label new
                    text: 'Ask the platform for the user''s age range, then check it against the minimum age your app needs.';
                    fontSize: 16;
                    color: '#6B6B6B';
                    yourself);
                yourself);
            add: (Card new
                padding: 20;
                backgroundColor: '#F5F5F7';
                add: (VerticalStack new
                    spacing: 16;
                    add: (DockPanel new
                        equalChildren: true;
                        spacing: 14;
                        add: (Card new
                            width: 64;
                            height: 64;
                            backgroundColor: '#E8DEF8';
                            add: (Label new text: '🪪'; fontSize: 28; alignment: #center; yourself);
                            yourself);
                        add: (VerticalStack new
                            spacing: 2;
                            alignment: #center;
                            add: (Label new text: 'Platform'; fontSize: 13; color: '#6B6B6B'; yourself);
                            add: (Label new text: ((model at: #platformName) asString); fontSize: 17; color: '#1C1C1E'; yourself);
                            add: (Label new
                                text: 'Google Play Age Signals API (Android) / Declared Age Range (iOS)';
                                fontSize: 13;
                                color: '#6B6B6B';
                                yourself);
                            yourself);
                        yourself);
                    add: (DockPanel new
                        equalChildren: true;
                        spacing: 8;
                        add: (Label new text: 'Minimum age requested'; alignment: #center; fontSize: 16; color: '#6B6B6B'; yourself);
                        add: (Card new
                            padding: 12;
                            backgroundColor: '#E8DEF8';
                            add: (Label new text: (((model at: #minimumAge) asString) , '+'); fontSize: 16; color: '#1C1C1E'; yourself);
                            yourself);
                        yourself);
                    add: (Button new
                        text: btnText;
                        padding: 20;
                        cornerRadius: 14;
                        backgroundColor: (verifying ifTrue: [ '#9E9E9E' ] ifFalse: [ '#512BD4' ]);
                        fontSize: 16;
                        foregroundColor: '#FFFFFF';
                        alignment: #stretch;
                        onTap: [ verifying ifFalse: [ dispatch value: #checkAgeClicked ] ];
                        yourself);
                    add: (Label new text: ((model at: #status) asString); fontSize: 14; color: '#512BD4'; yourself);
                    yourself);
                yourself);
            add: (((model at: #resultVisible) == true) ifTrue: [
                Card new
                    padding: 20;
                    backgroundColor: (((model at: #resultBorderState) == #Success)
                        ifTrue: [ '#E8F5E9' ]
                        ifFalse: [ '#FFF3E0' ]);
                    add: (VerticalStack new
                        spacing: 12;
                        add: (Label new text: ((model at: #resultTitle) asString); fontSize: 22; color: '#1C1C1E'; yourself);
                        add: (Label new text: ((model at: #resultMessage) asString); fontSize: 16; color: '#1C1C1E'; yourself);
                        add: (((model at: #detailVisible) == true) ifTrue: [
                            Card new
                                padding: 12;
                                backgroundColor: '#FFFFFF';
                                add: (VerticalStack new
                                    spacing: 4;
                                    add: (Label new text: 'Platform message'; fontSize: 13; color: '#6B6B6B'; yourself);
                                    add: (Label new text: ((model at: #detailMessage) asString); fontSize: 13; color: '#6B6B6B'; yourself);
                                    yourself);
                                yourself
                        ] ifFalse: [
                            Label new text: ''; fontSize: 1; yourself
                        ]);
                        add: (((model at: #rangeVisible) == true) ifTrue: [
                            VerticalStack new
                                spacing: 10;
                                add: (DockPanel new
                                    equalChildren: true;
                                    spacing: 12;
                                    add: (Card new
                                        padding: 12;
                                        backgroundColor: '#FFFFFF';
                                        add: (VerticalStack new
                                            add: (Label new text: 'From'; alignment: #center; fontSize: 13; color: '#6B6B6B'; yourself);
                                            add: (Label new text: ((model at: #minAgeText) asString); alignment: #center; fontSize: 34; color: '#1C1C1E'; yourself);
                                            add: (Label new text: 'years'; alignment: #center; fontSize: 13; color: '#6B6B6B'; yourself);
                                            yourself);
                                        yourself);
                                    add: (Card new
                                        padding: 12;
                                        backgroundColor: '#FFFFFF';
                                        add: (VerticalStack new
                                            add: (Label new text: 'To'; alignment: #center; fontSize: 13; color: '#6B6B6B'; yourself);
                                            add: (Label new text: ((model at: #maxAgeText) asString); alignment: #center; fontSize: 34; color: '#1C1C1E'; yourself);
                                            add: (Label new text: 'years'; alignment: #center; fontSize: 13; color: '#6B6B6B'; yourself);
                                            yourself);
                                        yourself);
                                    yourself);
                                add: (DockPanel new
                                    equalChildren: true;
                                    spacing: 8;
                                    add: (Label new text: 'Verification method'; alignment: #center; fontSize: 13; color: '#6B6B6B'; yourself);
                                    add: (Label new text: ((model at: #methodText) asString); alignment: #end; fontSize: 14; color: '#1C1C1E'; yourself);
                                    yourself);
                                add: (((model at: #userStatusVisible) == true) ifTrue: [
                                    DockPanel new
                                        equalChildren: true;
                                        spacing: 8;
                                        add: (Label new text: 'User status'; alignment: #center; fontSize: 13; color: '#6B6B6B'; yourself);
                                        add: (Label new text: ((model at: #userStatusText) asString); alignment: #end; fontSize: 14; color: '#1C1C1E'; yourself);
                                        yourself
                                ] ifFalse: [
                                    Label new text: ''; fontSize: 1; yourself
                                ]);
                                yourself
                        ] ifFalse: [
                            Label new text: ''; fontSize: 1; yourself
                        ]);
                        yourself);
                    yourself
            ] ifFalse: [
                Label new text: ''; fontSize: 1; yourself
            ]);
            add: (VerticalStack new
                spacing: 10;
                add: (Label new text: 'Platform requirements'; padding: 4; fontSize: 13; color: '#6B6B6B'; yourself);
                add: (Card new
                    padding: 14;
                    backgroundColor: '#F5F5F7';
                    add: (VerticalStack new
                        spacing: 14;
                        add: (Label new
                            text: 'Android: Play Age Signals API — Live uses FakeAgeSignalsManager VERIFIED until Platforms/Android wires the real NuGet.';
                            fontSize: 14;
                            color: '#6B6B6B';
                            yourself);
                        add: (Label new
                            text: 'iOS: Declared Age Range — requires entitlement + physical device (Simulator returns an error).';
                            fontSize: 14;
                            color: '#6B6B6B';
                            yourself);
                        add: (Label new
                            text: 'Windows: Age consent API — UserAgeConsentGroup checks.';
                            fontSize: 14;
                            color: '#6B6B6B';
                            yourself);
                        yourself);
                    yourself);
                yourself);
            yourself);
        yourself
]
