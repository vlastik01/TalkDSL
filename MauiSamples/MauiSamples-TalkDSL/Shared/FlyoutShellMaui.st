"Migrated from MAUI AppFlyoutPage.xaml + FlyoutShellViewModel"

SmalltalkMVUApp subclass: #MigratedFlyoutApp
    instanceVariableNames: ''
    classVariableNames: ''.

MigratedFlyoutApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isFlyoutOpen -> false.
        #route -> 'Home'.
        #menuItems -> #( 'Home' 'Tasks' 'Settings' )
    }
]

MigratedFlyoutApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #toggleFlyout -> [
            model at: #isFlyoutOpen putImmutable: ((model at: #isFlyoutOpen) ifTrue: [ false ] ifFalse: [ true ])
        ].
        #closeFlyout -> [ model at: #isFlyoutOpen putImmutable: false ].
        #selectHome -> [
            | next |
            FlyoutChrome applyStatusBarForRoute: 'Home'.
            next := model.
            next := next at: #route putImmutable: 'Home'.
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #selectTasks -> [
            | next |
            FlyoutChrome applyStatusBarForRoute: 'Tasks'.
            next := model.
            next := next at: #route putImmutable: 'Tasks'.
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #selectSettings -> [
            | next |
            FlyoutChrome applyStatusBarForRoute: 'Settings'.
            next := model.
            next := next at: #route putImmutable: 'Settings'.
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #selectMenuItem -> [
            | next |
            FlyoutChrome applyStatusBarForRoute: (msg at: #value).
            next := model.
            next := next at: #route putImmutable: (msg at: #value).
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #_ -> [ model ]
    }
]

MigratedFlyoutApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Flyout new
        isOpen: (model at: #isFlyoutOpen);
        paneWidth: 280;
        onDismiss: [ dispatch value: #closeFlyout ];
        flyout: (VerticalStack new
            padding: 16;
            spacing: 12;
            backgroundColor: '#FFFFFF';
            add: (Label new
                text: 'Menu';
                fontSize: 22;
                bold;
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
            add: (Button new
                text: 'Home';
                foregroundColor: '#FFFFFF';
                backgroundColor: '#512BD4';
                cornerRadius: 8;
                padding: 14;
                onTap: [ dispatch value: #selectHome ];
                yourself);
            add: (Button new
                text: 'Tasks';
                foregroundColor: '#FFFFFF';
                backgroundColor: '#512BD4';
                cornerRadius: 8;
                padding: 14;
                onTap: [ dispatch value: #selectTasks ];
                yourself);
            add: (Button new
                text: 'Settings';
                foregroundColor: '#FFFFFF';
                backgroundColor: '#512BD4';
                cornerRadius: 8;
                padding: 14;
                onTap: [ dispatch value: #selectSettings ];
                yourself);
            yourself);
        detail: (VerticalStack new
            spacing: 8;
            backgroundColor: '#FFFFFF';
            add: (HorizontalStack new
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
                add: (Label new
                    text: 'Detail';
                    alignment: #center;
                    fontSize: 17;
                    bold;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (VerticalStack new
                padding: 20;
                spacing: 12;
                add: (Button new
                    text: 'Open menu';
                    foregroundColor: '#FFFFFF';
                    backgroundColor: '#512BD4';
                    cornerRadius: 8;
                    padding: 14;
                    onTap: [ dispatch value: #toggleFlyout ];
                    yourself);
                add: (Label new
                    text: ('Route: ' , ((model at: #route) asString));
                    fontSize: 20;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            yourself);
        yourself
]

"Migrated from MAUI SimpleFlyoutPage.xaml + SimpleFlyoutViewModel"

SmalltalkMVUApp subclass: #MigratedFlyoutApp
    instanceVariableNames: ''
    classVariableNames: ''.

MigratedFlyoutApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #isFlyoutOpen -> false.
        #route -> 'Home'.
        #menuItems -> #( 'Home' 'Tasks' )
    }
]

MigratedFlyoutApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #toggleFlyout -> [
            model at: #isFlyoutOpen putImmutable: ((model at: #isFlyoutOpen) ifTrue: [ false ] ifFalse: [ true ])
        ].
        #closeFlyout -> [ model at: #isFlyoutOpen putImmutable: false ].
        #selectHome -> [
            | next |
            next := model.
            next := next at: #route putImmutable: 'Home'.
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #selectTasks -> [
            | next |
            next := model.
            next := next at: #route putImmutable: 'Tasks'.
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #selectMenuItem -> [
            | next |
            next := model.
            next := next at: #route putImmutable: (msg at: #value).
            next := next at: #isFlyoutOpen putImmutable: false.
            next
        ].
        #_ -> [ model ]
    }
]

MigratedFlyoutApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Flyout new
        isOpen: (model at: #isFlyoutOpen);
        paneWidth: 280;
        onDismiss: [ dispatch value: #closeFlyout ];
        flyout: (VerticalStack new
            padding: 16;
            spacing: 12;
            backgroundColor: '#FFFFFF';
            add: (Label new
                text: 'Menu';
                fontSize: 22;
                bold;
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
            add: (Button new
                text: 'Home';
                foregroundColor: '#FFFFFF';
                backgroundColor: '#512BD4';
                cornerRadius: 8;
                padding: 14;
                onTap: [ dispatch value: #selectHome ];
                yourself);
            add: (Button new
                text: 'Tasks';
                foregroundColor: '#FFFFFF';
                backgroundColor: '#512BD4';
                cornerRadius: 8;
                padding: 14;
                onTap: [ dispatch value: #selectTasks ];
                yourself);
            yourself);
        detail: (VerticalStack new
            spacing: 0;
            backgroundColor: '#FFFFFF';
            add: (HorizontalStack new
                spacing: 12;
                padding: 10;
                backgroundColor: '#FFFFFF';
                add: (Button new
                    text: 'Menu';
                    foregroundColor: '#1C1C1E';
                    backgroundColor: '#FFFFFF';
                    cornerRadius: 8;
                    padding: 8;
                    onTap: [ dispatch value: #toggleFlyout ];
                    yourself);
                add: (Label new
                    text: 'Detail';
                    fontSize: 17;
                    bold;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (VerticalStack new
                padding: 20;
                spacing: 12;
                backgroundColor: '#FFFFFF';
                add: (Button new
                    text: 'Open menu';
                    foregroundColor: '#FFFFFF';
                    backgroundColor: '#512BD4';
                    cornerRadius: 8;
                    padding: 14;
                    onTap: [ dispatch value: #toggleFlyout ];
                    yourself);
                add: (Label new
                    text: ('Route: ' , ((model at: #route) asString));
                    fontSize: 20;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            yourself);
        yourself
]

"Migrated from MAUI MainPage.xaml + MainViewModel"

SmalltalkMVUApp subclass: #FlyoutShellMauiApp
    instanceVariableNames: ''
    classVariableNames: ''.

FlyoutShellMauiApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #count -> 0.
        #step -> 1.
        #newTaskText -> ''.
        #status -> 'Ready'.
        #quoteResponse -> 'Click Fetch Quote'.
        #darkMode -> true.
        #tasks -> #( 'Audit MAUI XAML' 'Convert ViewModel to MVU' ).
        #statefulButtonState -> 'Normal'
    }
]

FlyoutShellMauiApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setDarkMode -> [ model at: #darkMode putImmutable: (msg at: #value) ].
        #setNewTaskText -> [ model at: #newTaskText putImmutable: (msg at: #value) ].
        #increment -> [ model at: #count putImmutable: ((model at: #count) + (model at: #step)) ].
        #decrement -> [ model at: #count putImmutable: ((model at: #count) - (model at: #step)) ].
        #reset -> [
            | next |
            next := model.
            next := next at: #count putImmutable: 0.
            next := next at: #status putImmutable: 'Counter reset'.
            next
        ].
        #addTask -> [
            (((model at: #newTaskText) == '') ifTrue: [ model ] ifFalse: [
                | next |
                next := model.
                next := next at: #tasks putImmutable: ((next at: #tasks) addImmutable: (next at: #newTaskText)).
                next := next at: #newTaskText putImmutable: ''.
                next := next at: #status putImmutable: 'Task added'.
                next
            ])
        ].
        #removeLastTask -> [
            (((((model at: #tasks) size) > 0) ifTrue: [
                model at: #tasks putImmutable: ((model at: #tasks) removeAtImmutable: ((model at: #tasks) size))
            ] ifFalse: [ model ]))
        ].
        #fetchQuote -> [
            (model at: #status putImmutable: 'Fetching...') withCmd: ((Http get: 'https://httpbin.org/uuid') toCmdKey: #fetchQuote onSuccess: [ :body |
                #{
                    #type -> #fetchQuoteLoaded.
                    #payload -> body
                }
            ] onError: [ :err |
                #{
                    #type -> #fetchQuoteFailed.
                    #error -> err
                }
            ])
        ].
        #setStatefulButtonState -> [ model at: #statefulButtonState putImmutable: (msg at: #value) ].
        #fetchQuoteLoaded -> [
            | next |
            next := model.
            next := next at: #status putImmutable: 'Loaded'.
            next := next at: #quoteResponse putImmutable: (msg at: #payload).
            next
        ].
        #fetchQuoteFailed -> [
            | next |
            next := model.
            next := next at: #status putImmutable: 'Error'.
            next := next at: #quoteResponse putImmutable: (msg at: #error).
            next
        ].
        #_ -> [ model ]
    }
]

FlyoutShellMauiApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 14;
            add: (Label new
                text: 'MAUI Task Counter';
                fontSize: 24;
                bold;
                color: '#1C1C1E';
                yourself);
            add: (Card new
                padding: 14;
                cornerRadius: 10;
                backgroundColor: '#1E1E2E';
                add: (VerticalStack new
                    spacing: 10;
                    add: (Label new
                        text: ('Count: ' , ((model at: #count) asString));
                        fontSize: 20;
                        bold;
                        color: #white;
                        yourself);
                    add: (HorizontalStack new
                        spacing: 10;
                        add: (Button new
                            text: '-';
                            padding: 12;
                            cornerRadius: 8;
                            backgroundColor: '#512BD4';
                            foregroundColor: #white;
                            onTap: [ dispatch value: #decrement ];
                            yourself);
                        add: (Button new
                            text: '+';
                            padding: 12;
                            cornerRadius: 8;
                            backgroundColor: '#512BD4';
                            foregroundColor: #white;
                            onTap: [ dispatch value: #increment ];
                            yourself);
                        add: (Button new
                            text: 'Reset';
                            padding: 12;
                            cornerRadius: 8;
                            backgroundColor: '#512BD4';
                            foregroundColor: #white;
                            onTap: [ dispatch value: #reset ];
                            yourself);
                        yourself);
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 10;
                add: (TextField new
                    text: ((model at: #newTaskText) asString);
                    onChange: [ :val |
                        dispatch value: #{
                            #type -> #setNewTaskText.
                            #value -> val
                        }
                    ];
                    placeholder: 'Enter a new task...';
                    yourself);
                add: (Button new
                    text: 'Add Task';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#512BD4';
                    foregroundColor: #white;
                    onTap: [ dispatch value: #addTask ];
                    yourself);
                add: (Button new
                    text: 'Remove Last';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#512BD4';
                    foregroundColor: #white;
                    onTap: [ dispatch value: #removeLastTask ];
                    yourself);
                yourself);
            add: (ListView new
                items: (model at: #tasks);
                spacing: 8;
                yourself);
            add: (HorizontalStack new
                spacing: 10;
                add: (Button new
                    text: 'Fetch Quote';
                    padding: 12;
                    cornerRadius: 8;
                    backgroundColor: '#512BD4';
                    foregroundColor: #white;
                    onTap: [ dispatch value: #fetchQuote ];
                    yourself);
                add: (Label new
                    text: ('Status: ' , ((model at: #status) asString));
                    fontSize: 14;
                    color: '#1C1C1E';
                    yourself);
                yourself);
            add: (Label new
                text: ((model at: #quoteResponse) asString);
                fontSize: 13;
                color: '#1C1C1E';
                yourself);
            add: (Label new
                text: 'Tap to refresh quote';
                fontSize: 14;
                color: '#512BD4';
                onTap: [ dispatch value: #fetchQuote ];
                yourself);
            add: (Label new
                text: 'Behavior-driven increment';
                fontSize: 14;
                color: '#1C1C1E';
                onTap: [ dispatch value: #increment ];
                yourself);
            add: ((model at: #statefulButtonState) match: #{
                #Disabled -> [
                    Button new
                        text: 'Stateful';
                        padding: 12;
                        cornerRadius: 8;
                        onTap: [ dispatch value: #reset ];
                        backgroundColor: '#C6C6C8';
                        foregroundColor: '#8E8E93';
                        color: '#8E8E93';
                        opacity: 0.6;
                        yourself
                ].
                #Normal -> [
                    Button new
                        text: 'Stateful';
                        padding: 12;
                        cornerRadius: 8;
                        onTap: [ dispatch value: #reset ];
                        backgroundColor: '#512BD4';
                        foregroundColor: #white;
                        color: #white;
                        yourself
                ].
                #_ -> [
                    Button new
                        text: 'Stateful';
                        padding: 12;
                        cornerRadius: 8;
                        backgroundColor: '#512BD4';
                        foregroundColor: #white;
                        onTap: [ dispatch value: #reset ];
                        yourself
                ]
            });
            add: (Switch new
                isOn: (model at: #darkMode);
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setDarkMode.
                        #value -> val
                    }
                ];
                yourself);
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
