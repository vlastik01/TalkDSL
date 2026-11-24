SmalltalkMVUApp subclass: #CounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

CounterApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #count -> 0. #step -> 1 }
]

CounterApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | count step |
    count := model at: #count.
    step := model at: #step.
    (msg == #increment) ifTrue: [ ^ model at: #count putImmutable: (count + step) ].
    (msg == #decrement) ifTrue: [ ^ model at: #count putImmutable: (count - step) ].
    ^ model
]

CounterApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 16;
        padding: 24;
        add: (Label new text: ('Count: ', (model at: #count) asString); fontSize: 28; bold);
        add: (HorizontalStack new
            spacing: 20;
            add: (Button new text: '-'; onTap: [ dispatch value: #decrement ]);
            add: (Button new text: '+'; onTap: [ dispatch value: #increment ]);
            yourself);
        yourself
]

CounterApp >> runDevBenchmark [
    <protocol: 'dev-playground'>
    ^ 1000 * 42
]

SmalltalkMVUApp subclass: #TodoApp
    instanceVariableNames: ''
    classVariableNames: ''.

TodoApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #items -> #( 'Design SmallSharp AST' 'Extract Native Project' 'Ship Zero-Bridge App' ) }
]

TodoApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | items |
    items := model at: #items.
    ^ msg match: #{
        #addSample -> [ model at: #items putImmutable: (items addImmutable: 'New Task Item') ].
        #removeLast -> [ model at: #items putImmutable: (items removeAtImmutable: (items size)) ].
        #_ -> [ model ]
    }
]

TodoApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 14;
        padding: 20;
        add: (Label new text: 'SmallSharp Todo List'; fontSize: 24; bold);
        add: (HorizontalStack new
            spacing: 10;
            add: (Button new text: '+ Add Task'; onTap: [ dispatch value: #addSample ]);
            add: (Button new text: 'Remove Last'; onTap: [ dispatch value: #removeLast ]);
            yourself);
        add: (ListView new items: (model at: #items); spacing: 8);
        yourself
]

SmalltalkObject subclass: #CheckoutService
    instanceVariableNames: 'lastTotal lastSyncReceipt'
    classVariableNames: ''.

CheckoutService >> processOrderAmount: amount taxRate: rate userId: uid [
    <protocol: 'cross-language-interop'>
    | total syncEngine |
    total := PricingEngine calculateTotalFor: amount taxRate: rate.
    lastTotal := total.
    syncEngine := OfflineSyncEngine new.
    lastSyncReceipt := syncEngine enqueueId: uid payload: '{"status":"paid"}'.
    ^ lastSyncReceipt
]

SmalltalkObject subclass: #DevScratchpadHelper
    instanceVariableNames: ''
    classVariableNames: ''.

DevScratchpadHelper >> inspectLiveEnvironment [
    <protocol: 'dev-playground'>
    ^ 'Only exists in development image — pruned from extracted native builds!'
]

CounterApp subclass: #MyCounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

MyCounterApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ (super view: model dispatch: dispatch) backgroundColor: #blue; yourself
]

SmalltalkMVUApp subclass: #AsyncDemoApp
    instanceVariableNames: ''
    classVariableNames: ''.

AsyncDemoApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #status -> 'Idle'. #ticks -> 0. #response -> 'Click Start Timer or Fetch HTTP' }
]

AsyncDemoApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #startTimer -> [
            (model at: #status putImmutable: 'Timer running (800ms)...')
                withCmd: (Cmd delay: 800 key: #timer msg: #timerDone)
        ].
        #timerDone -> [
            ((model at: #status putImmutable: 'Timer completed')
                at: #ticks putImmutable: ((model at: #ticks) + 1))
        ].
        #fetchHttp -> [
            (model at: #status putImmutable: 'Fetching https://httpbin.org/uuid ...')
                withCmd: ((Http get: 'https://httpbin.org/uuid')
                    toCmdKey: #fetchHttp
                    onSuccess: [ :body | #{ #type -> #httpLoaded. #payload -> body } ]
                    onError: [ :err | #{ #type -> #httpFailed. #error -> err } ])
        ].
        #httpLoaded -> [
            ((model at: #status putImmutable: 'HTTP Loaded')
                at: #response putImmutable: (msg at: #payload))
        ].
        #httpFailed -> [
            ((model at: #status putImmutable: 'HTTP Error')
                at: #response putImmutable: (msg at: #error))
        ].
        #cancelAll -> [
            (model at: #status putImmutable: 'Cancelled in-flight commands')
                withCmd: (Cmd batch: #( (Cmd cancel: #timer) (Cmd cancel: #fetchHttp) ))
        ].
        #_ -> [ model ]
    }
]

AsyncDemoApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 14;
        padding: 20;
        add: (Label new text: 'SmallSharp Async MVU Demo'; fontSize: 24; bold);
        add: (Label new text: ('Status: ', (model at: #status) asString); fontSize: 16);
        add: (Label new text: ('Completed Timers: ', (model at: #ticks) asString); fontSize: 16);
        add: (Label new text: ('Response: ', (model at: #response) asString); fontSize: 14);
        add: (HorizontalStack new
            spacing: 10;
            add: (Button new text: 'Start Timer (800ms)'; onTap: [ dispatch value: #startTimer ]);
            add: (Button new text: 'Fetch HTTP'; onTap: [ dispatch value: #fetchHttp ]);
            add: (Button new text: 'Cancel Active'; onTap: [ dispatch value: #cancelAll ]);
            yourself);
        yourself
]
