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
        #closeFlyout -> [
            model at: #isFlyoutOpen putImmutable: false
        ].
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
        #_ -> [ model ]
    }
]

MigratedFlyoutApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Flyout new
        isOpen: (model at: #isFlyoutOpen);
        paneWidth: 260;
        onDismiss: [ dispatch value: #closeFlyout ];
        flyout: (VerticalStack new
            padding: 16;
            spacing: 12;
            add: (Label new text: 'Menu'; fontSize: 22; bold; yourself);
            add: (ListView new items: (model at: #menuItems); spacing: 8; yourself);
            add: (Button new text: 'Home'; onTap: [ dispatch value: #selectHome ]; yourself);
            add: (Button new text: 'Tasks'; onTap: [ dispatch value: #selectTasks ]; yourself);
            add: (Button new text: 'Settings'; onTap: [ dispatch value: #selectSettings ]; yourself);
            yourself);
        detail: (VerticalStack new
            padding: 20;
            spacing: 12;
            add: (Button new text: 'Open menu'; onTap: [ dispatch value: #toggleFlyout ]; yourself);
            add: (Label new text: ('Route: ', (model at: #route) asString); fontSize: 20; yourself);
            yourself);
        yourself
]

"Shared fallback for the migrated flyout status bar. Platform files override this selector."
SmalltalkObject subclass: #FlyoutChrome
    instanceVariableNames: ''
    classVariableNames: ''.

FlyoutChrome class >> applyStatusBarForRoute: route [
    <protocol: 'native-shared'>
    ^ 'status:' , route asString
]
