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
                foregroundColor: '#007AFF';
                backgroundColor: '#00000000';
                cornerRadius: 0;
                padding: 8;
                onTap: [ dispatch value: #selectHome ];
                yourself);
            add: (Button new
                text: 'Tasks';
                foregroundColor: '#007AFF';
                backgroundColor: '#00000000';
                cornerRadius: 0;
                padding: 8;
                onTap: [ dispatch value: #selectTasks ];
                yourself);
            add: (Button new
                text: 'Settings';
                foregroundColor: '#007AFF';
                backgroundColor: '#00000000';
                cornerRadius: 0;
                padding: 8;
                onTap: [ dispatch value: #selectSettings ];
                yourself);
            yourself);
        detail: (VerticalStack new
            spacing: 0;
            backgroundColor: '#FFFFFF';
            add: (VerticalStack new
                spacing: 0;
                backgroundColor: '#FFFFFF';
                add: (Label new
                    text: 'Detail';
                    fontSize: 17;
                    bold;
                    color: '#1C1C1E';
                    padding: 12;
                    yourself);
                yourself);
            add: (VerticalStack new
                padding: 20;
                spacing: 12;
                backgroundColor: '#FFFFFF';
                add: (Button new
                    text: 'Open menu';
                    foregroundColor: '#007AFF';
                    backgroundColor: '#00000000';
                    cornerRadius: 0;
                    padding: 8;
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

"Shared fallback for the migrated flyout status bar. Platform files override this selector."

SmalltalkObject subclass: #FlyoutChrome
    instanceVariableNames: ''
    classVariableNames: ''.

FlyoutChrome class >> applyStatusBarForRoute: route [
    <protocol: 'native-shared'>
    ^ 'status:' , (route asString)
]
