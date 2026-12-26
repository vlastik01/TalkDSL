"Migrated from MAUI MainPage.xaml + MainViewModel"

SmalltalkMVUApp subclass: #BehaviorsEffectsMauiApp
    instanceVariableNames: ''
    classVariableNames: ''.

BehaviorsEffectsMauiApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #status -> 'Ready — try Behaviors & Effects below.'.
        #email -> ''.
        #notes -> 'Select-all demo text'.
        #tapCount -> 0.
        #highlightOn -> false
    }
]

BehaviorsEffectsMauiApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setEmail -> [ model at: #email putImmutable: (msg at: #value) ].
        #setNotes -> [ model at: #notes putImmutable: (msg at: #value) ].
        #incrementTap -> [
            | next |
            next := model.
            next := next at: #tapCount putImmutable: ((next at: #tapCount) + 1).
            next := next at: #status putImmutable: ('EventToCommandBehavior fired. Taps: ' , (((next at: #tapCount)) asString)).
            next
        ].
        #submitEmail -> [
            | email |
            "MAUI Entry.Completed → EventToCommandBehavior → Status label under the title."
            email := (model at: #email) asString.
            (email trim isEmpty) ifTrue: [ model at: #status putImmutable: 'Email Entry Completed — empty.' ] ifFalse: [
                model at: #status putImmutable: (('Email Entry Completed — ''' , email) , '''')
            ]
        ].
        #toggleHighlight -> [
            | next |
            next := model.
            next := next at: #highlightOn putImmutable: ((next at: #highlightOn) ifTrue: [ false ] ifFalse: [ true ]).
            next := next at: #status putImmutable: ((next at: #highlightOn) ifTrue: [ 'Highlight effect ON' ] ifFalse: [ 'Highlight effect OFF' ]).
            next
        ].
        #clearStatus -> [
            | next |
            next := model.
            next := next at: #status putImmutable: 'Cleared.'.
            next := next at: #tapCount putImmutable: 0.
            next := next at: #email putImmutable: ''.
            next := next at: #notes putImmutable: ''.
            next := next at: #highlightOn putImmutable: false.
            next
        ].
        #_ -> [ model ]
    }
]

BehaviorsEffectsMauiApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 12;
            add: (Label new
                text: 'MAUI Behaviors & Effects';
                fontSize: 22;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: ((model at: #status) asString);
                fontSize: 14;
                color: '#007AFF';
                yourself);
            add: (Label new
                text: '1. EventToCommandBehavior (Button.Clicked)';
                padding: 0;
                fontSize: 16;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Button new
                text: (('Tap count: ' , ((model at: #tapCount) asString)) , ' — tap me');
                backgroundColor: '#E8F1FF';
                foregroundColor: '#007AFF';
                cornerRadius: 0;
                padding: 8;
                alignment: #stretch;
                onTap: [ dispatch value: #incrementTap ];
                yourself);
            add: (Label new
                text: '2. EventToCommandBehavior (Entry.Completed)';
                padding: 0;
                fontSize: 16;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #email) asString);
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setEmail.
                        #value -> val
                    }
                ];
                placeholder: 'Email — press Return / Done';
                onSubmit: [ dispatch value: #submitEmail ];
                yourself);
            add: (Label new
                text: '3. Custom SelectAllOnFocusBehavior';
                padding: 0;
                fontSize: 16;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                text: ((model at: #notes) asString);
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setNotes.
                        #value -> val
                    }
                ];
                placeholder: 'Focus me — selects all text';
                selectAllOnFocus: true;
                yourself);
            add: (Label new
                text: '4. TintBackgroundBehavior';
                padding: 0;
                fontSize: 16;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 14;
                opacity: 1;
                backgroundColor: '#E8F1FF';
                add: (Label new
                    text: 'Tint from Behavior BackgroundColor / Opacity';
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (Label new
                text: '5. FocusBorderEffect (RoutingEffect)';
                padding: 0;
                fontSize: 16;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (TextField new
                placeholder: 'Effect draws green focus border';
                focusBorderColor: '#34C759';
                yourself);
            add: (Label new
                text: '6. EventToCommandBehavior (Clicked)';
                padding: 0;
                fontSize: 16;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Button new
                text: 'Toggle highlight flag';
                backgroundColor: '#E8F1FF';
                foregroundColor: '#007AFF';
                cornerRadius: 0;
                padding: 8;
                alignment: #stretch;
                onTap: [ dispatch value: #toggleHighlight ];
                yourself);
            add: (Label new
                text: ('HighlightOn: ' , ((model at: #highlightOn) asString));
                fontSize: 14;
                color: '#1C1C1E';
                yourself);
            add: (Button new
                text: 'Clear / Reset';
                backgroundColor: '#007AFF';
                foregroundColor: #white;
                cornerRadius: 0;
                padding: 8;
                alignment: #stretch;
                onTap: [ dispatch value: #clearStatus ];
                yourself);
            yourself);
        yourself
]
