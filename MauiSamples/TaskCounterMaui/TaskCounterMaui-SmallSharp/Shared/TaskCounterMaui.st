"Migrated from MAUI MainPage.xaml + MainViewModel"
SmalltalkMVUApp subclass: #TaskCounterMauiApp
    instanceVariableNames: ''
    classVariableNames: ''.

TaskCounterMauiApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #count -> 0.
        #step -> 1.
        #newTaskText -> ''.
        #status -> 'Ready'.
        #quoteResponse -> 'Click Fetch Quote'.
        #darkMode -> true.
        #tasks -> #( 'Audit MAUI XAML' 'Convert ViewModel to MVU' )
    }
]

TaskCounterMauiApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #setDarkMode -> [
            model at: #darkMode putImmutable: (msg at: #value)
        ].
        #setNewTaskText -> [
            model at: #newTaskText putImmutable: (msg at: #value)
        ].
        #increment -> [
            model at: #count putImmutable: ((model at: #count) + (model at: #step))
        ].
        #decrement -> [
            model at: #count putImmutable: ((model at: #count) - (model at: #step))
        ].
        #reset -> [
            | next |
            next := model.
            next := next at: #count putImmutable: 0.
            next := next at: #status putImmutable: 'Counter reset'.
            next
        ].
        #addTask -> [
            (((model at: #newTaskText) == '')
                ifTrue: [ model ]
                ifFalse: [
                | next |
                next := model.
                next := next at: #tasks putImmutable: ((next at: #tasks) addImmutable: (next at: #newTaskText)).
                next := next at: #newTaskText putImmutable: ''.
                next := next at: #status putImmutable: 'Task added'.
                next
                ])
        ].
        #removeLastTask -> [
            (((((model at: #tasks) size) > 0) ifTrue: [ model at: #tasks putImmutable: ((model at: #tasks) removeAtImmutable: ((model at: #tasks) size)) ] ifFalse: [ model ]))
        ].
        #fetchQuote -> [
            (model at: #status putImmutable: 'Fetching...')
                withCmd: ((Http get: 'https://httpbin.org/uuid')
                toCmdKey: #fetchQuote
                onSuccess: [ :body | #{ #type -> #fetchQuoteLoaded. #payload -> body } ]
                onError: [ :err | #{ #type -> #fetchQuoteFailed. #error -> err } ])
        ].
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

TaskCounterMauiApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ ScrollView new
        add: (VerticalStack new
            padding: 20;
            spacing: 14;
            add: (Label new text: 'MAUI Task Counter'; fontSize: 24; bold; yourself);
            add: (Card new
                padding: 14;
                cornerRadius: 10;
                backgroundColor: '#1E1E2E';
                add: (VerticalStack new
                    spacing: 10;
                    add: (Label new text: ('Count: ', (model at: #count) asString); fontSize: 20; bold; yourself);
                    add: (HorizontalStack new
                        spacing: 10;
                        add: (Button new text: '-'; onTap: [ dispatch value: #decrement ]; yourself);
                        add: (Button new text: '+'; onTap: [ dispatch value: #increment ]; yourself);
                        add: (Button new text: 'Reset'; onTap: [ dispatch value: #reset ]; yourself);
                        yourself);
                    yourself);
                yourself);
            add: (HorizontalStack new
                spacing: 10;
                add: (TextField new text: (model at: #newTaskText) asString; onChange: [ :val | dispatch value: #{ #type -> #setNewTaskText. #value -> val } ]; placeholder: 'Enter a new task...'; yourself);
                add: (Button new text: 'Add Task'; onTap: [ dispatch value: #addTask ]; yourself);
                add: (Button new text: 'Remove Last'; onTap: [ dispatch value: #removeLastTask ]; yourself);
                yourself);
            add: (ListView new items: (model at: #tasks); spacing: 8; yourself);
            add: (HorizontalStack new
                spacing: 10;
                add: (Button new text: 'Fetch Quote'; onTap: [ dispatch value: #fetchQuote ]; yourself);
                add: (Label new text: ('Status: ', (model at: #status) asString); fontSize: 14; yourself);
                yourself);
            add: (Label new text: (model at: #quoteResponse) asString; fontSize: 13; yourself);
            add: (Switch new isOn: (model at: #darkMode); onChange: [ :val | dispatch value: #{ #type -> #setDarkMode. #value -> val } ]; yourself);
            yourself);
        yourself
]
