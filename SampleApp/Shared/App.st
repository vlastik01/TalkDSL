SmalltalkMVUApp subclass: #CounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

CounterApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #count -> 0.
        #step -> 1
    }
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
        text: ((model at: #count) asString);
        spacing: 16;
        padding: 24;
        onTap: [ dispatch value: #decrement ];
        add: (Label new
            text: ('Count: ' , ((model at: #count) asString));
            fontSize: 28;
            bold;
            yourself);
        add: (HorizontalStack new
            spacing: 20;
            add: (Button new
                text: '-';
                onTap: [ dispatch value: #decrement ];
                yourself);
            add: (Button new
                text: '+';
                onTap: [ dispatch value: #increment ];
                yourself);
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
    ^ #{ #items -> #( 'Design TalkDSL AST' 'Extract Native Project' 'Ship Zero-Bridge App' ) }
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
        add: (Label new
            text: 'TalkDSL Todo List';
            fontSize: 24;
            bold);
        add: (HorizontalStack new
            spacing: 10;
            add: (Button new
                text: '+ Add Task';
                onTap: [ dispatch value: #addSample ]);
            add: (Button new
                text: 'Remove Last';
                onTap: [ dispatch value: #removeLast ]);
            yourself);
        add: (ListView new
            items: (model at: #items);
            spacing: 8);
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
    ^ (super view: model dispatch: dispatch)
        backgroundColor: #blue;
        yourself
]

SmalltalkMVUApp subclass: #AsyncDemoApp
    instanceVariableNames: ''
    classVariableNames: ''.

AsyncDemoApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #status -> 'Idle'.
        #ticks -> 0.
        #response -> 'Click Start Timer or Fetch HTTP'
    }
]

AsyncDemoApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #startTimer -> [
            (model at: #status putImmutable: 'Timer running (800ms)...') withCmd: (Cmd delay: 800 key: #timer msg: #timerDone)
        ].
        #timerDone -> [
            ((model at: #status putImmutable: 'Timer completed') at: #ticks putImmutable: ((model at: #ticks) + 1))
        ].
        #fetchHttp -> [
            (model at: #status putImmutable: 'Fetching https://httpbin.org/uuid ...') withCmd: ((Http get: 'https://httpbin.org/uuid') toCmdKey: #fetchHttp onSuccess: [ :body |
                #{
                    #type -> #httpLoaded.
                    #payload -> body
                }
            ] onError: [ :err |
                #{
                    #type -> #httpFailed.
                    #error -> err
                }
            ])
        ].
        #httpLoaded -> [
            ((model at: #status putImmutable: 'HTTP Loaded') at: #response putImmutable: (msg at: #payload))
        ].
        #httpFailed -> [
            ((model at: #status putImmutable: 'HTTP Error') at: #response putImmutable: (msg at: #error))
        ].
        #cancelAll -> [
            (model at: #status putImmutable: 'Cancelled in-flight commands') withCmd: (Cmd batch: #( (Cmd cancel: #timer) (Cmd cancel: #fetchHttp) ))
        ].
        #_ -> [ model ]
    }
]

AsyncDemoApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 14;
        padding: 20;
        add: (Label new
            text: 'TalkDSL Async MVU Demo';
            fontSize: 24;
            bold);
        add: (Label new
            text: ('Status: ' , ((model at: #status) asString));
            fontSize: 16);
        add: (Label new
            text: ('Completed Timers: ' , ((model at: #ticks) asString));
            fontSize: 16);
        add: (Label new
            text: ('Response: ' , ((model at: #response) asString));
            fontSize: 14);
        add: (HorizontalStack new
            spacing: 10;
            add: (Button new
                text: 'Start Timer (800ms)';
                onTap: [ dispatch value: #startTimer ]);
            add: (Button new
                text: 'Fetch HTTP';
                onTap: [ dispatch value: #fetchHttp ]);
            add: (Button new
                text: 'Cancel Active';
                onTap: [ dispatch value: #cancelAll ]);
            yourself);
        yourself
]

SmalltalkMVUApp subclass: #AsyncTimerApp
    instanceVariableNames: ''
    classVariableNames: ''.

AsyncTimerApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #running -> false.
        #seconds -> 0.
        #banner -> 'Ready'.
        #result -> 'None'
    }
]

AsyncTimerApp >> subscriptions: model [
    <protocol: 'mvu-lifecycle'>
    (model at: #running) ifTrue: [ ^ Sub key: #clock every: 1000 dispatch: #tick ].
    ^ Sub none
]

AsyncTimerApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #toggle -> [
            | nextRunning |
            nextRunning := (model at: #running) ifTrue: [ false ] ifFalse: [ true ].
            (model at: #running putImmutable: nextRunning) at: #banner putImmutable: (nextRunning ifTrue: [ 'Timer running' ] ifFalse: [ 'Timer paused' ])
        ].
        #tick -> [ model at: #seconds putImmutable: ((model at: #seconds) + 1) ].
        #runJob -> [
            (model at: #banner putImmutable: 'Computing in background...') withCmd: (Cmd key: #compute run: [ (100 + 25) * 4 ] onSuccess: [ :val |
                #{
                    #type -> #jobDone.
                    #value -> val
                }
            ] onError: [ :err |
                #{
                    #type -> #jobFailed.
                    #error -> err
                }
            ])
        ].
        #jobDone -> [
            ((model at: #result putImmutable: ((msg at: #value) asString)) at: #banner putImmutable: 'Background job finished') withCmd: (Cmd delay: 1200 dispatch: #clearBanner)
        ].
        #jobFailed -> [
            (model at: #result putImmutable: ((msg at: #error) asString)) at: #banner putImmutable: 'Background job failed'
        ].
        #cancelJob -> [
            (model at: #banner putImmutable: 'Cancelled background job') withCmd: (Cmd batch: #( (Cmd cancel: #compute) (Cmd delay: 600 dispatch: #clearBanner) ))
        ].
        #clearBanner -> [ model at: #banner putImmutable: 'Ready' ].
        #_ -> [ model ]
    }
]

AsyncTimerApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 14;
        padding: 20;
        add: (Label new
            text: 'TalkDSL Multitasking (Cmd + Sub)';
            fontSize: 22;
            bold);
        add: (Label new
            text: ('Elapsed Seconds: ' , ((model at: #seconds) asString));
            fontSize: 18);
        add: (Label new
            text: ('Banner: ' , ((model at: #banner) asString));
            fontSize: 15);
        add: (Label new
            text: ('Last Job Result: ' , ((model at: #result) asString));
            fontSize: 15);
        add: (HorizontalStack new
            spacing: 10;
            add: (Button new
                text: 'Start / Pause Timer';
                onTap: [ dispatch value: #toggle ]);
            add: (Button new
                text: 'Run Background Job';
                onTap: [ dispatch value: #runJob ]);
            add: (Button new
                text: 'Cancel Job';
                onTap: [ dispatch value: #cancelJob ]);
            yourself);
        yourself
]

SmalltalkMVUApp subclass: #FlyoutMenuApp
    instanceVariableNames: ''
    classVariableNames: ''.

FlyoutMenuApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #menuOpen -> false.
        #page -> 'Home'
    }
]

FlyoutMenuApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ msg match: #{
        #toggleMenu -> [
            model at: #menuOpen putImmutable: ((model at: #menuOpen) ifTrue: [ false ] ifFalse: [ true ])
        ].
        #closeMenu -> [ model at: #menuOpen putImmutable: false ].
        #showHome -> [ (model at: #page putImmutable: 'Home') at: #menuOpen putImmutable: false ].
        #showSettings -> [
            (model at: #page putImmutable: 'Settings') at: #menuOpen putImmutable: false
        ].
        #_ -> [ model ]
    }
]

FlyoutMenuApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Flyout new
        isOpen: (model at: #menuOpen);
        paneWidth: 250;
        onDismiss: [ dispatch value: #closeMenu ];
        flyout: (VerticalStack new
            spacing: 12;
            padding: 16;
            backgroundColor: '#1E1E2E';
            add: (Label new
                text: 'Menu';
                fontSize: 20;
                bold;
                yourself);
            add: (Button new
                text: 'Home';
                onTap: [ dispatch value: #showHome ];
                yourself);
            add: (Button new
                text: 'Settings';
                onTap: [ dispatch value: #showSettings ];
                yourself);
            yourself);
        detail: (VerticalStack new
            spacing: 14;
            padding: 20;
            add: (Button new
                text: 'Open menu';
                onTap: [ dispatch value: #toggleMenu ];
                yourself);
            add: (Label new
                text: ('Page: ' , ((model at: #page) asString));
                fontSize: 22;
                bold;
                yourself);
            yourself);
        yourself
]
