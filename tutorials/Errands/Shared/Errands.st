"Errands — the app walked through in docs/authoring-a-mobile-app.html.
 A list of errands, a detail screen, and an About page behind a flyout menu.
 The same .st file is what Live, iOS, and Android run."

SmalltalkMVUApp subclass: #ErrandsApp
    instanceVariableNames: ''
    classVariableNames: ''.

ErrandsApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{
        #screen -> #list.
        #menuOpen -> false.
        #draft -> ''.
        #selected -> ''.
        #items -> #( 'Buy milk' 'Walk the dog' )
    }
]

ErrandsApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | rawType msgType |
    rawType := msg at: #type.
    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
    ^ msgType match: #{
        #toggleMenu -> [
            model at: #menuOpen putImmutable: ((model at: #menuOpen) ifTrue: [ false ] ifFalse: [ true ])
        ].
        #closeMenu -> [ model at: #menuOpen putImmutable: false ].
        #showList -> [
            (model at: #screen putImmutable: #list) at: #menuOpen putImmutable: false
        ].
        #showAbout -> [
            (model at: #screen putImmutable: #about) at: #menuOpen putImmutable: false
        ].
        #setDraft -> [ model at: #draft putImmutable: (msg at: #value) ].
        #addItem -> [
            (((model at: #draft) == '') ifTrue: [ model ] ifFalse: [
                | next |
                next := model at: #items putImmutable: ((model at: #items) addImmutable: (model at: #draft)).
                next at: #draft putImmutable: ''
            ])
        ].
        #openItem -> [
            (model at: #selected putImmutable: (msg at: #value)) at: #screen putImmutable: #detail
        ].
        #markDone -> [
            | items index next |
            items := model at: #items.
            index := items indexOf: (model at: #selected).
            next := (index > 0) ifTrue: [ model at: #items putImmutable: (items removeAtImmutable: index) ] ifFalse: [ model ].
            (next at: #selected putImmutable: '') at: #screen putImmutable: #list
        ].
        #back -> [ model at: #screen putImmutable: #list ].
        #_ -> [ model ]
    }
]

ErrandsApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Flyout new
        isOpen: (model at: #menuOpen);
        paneWidth: 260;
        onDismiss: [ dispatch value: #closeMenu ];
        flyout: (self menu: model dispatch: dispatch);
        detail: (self screen: model dispatch: dispatch);
        yourself
]

ErrandsApp >> menu: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        padding: 16;
        backgroundColor: '#102027';
        add: (Label new
            text: 'Errands';
            fontSize: 22;
            bold;
            color: '#E0F2F1';
            yourself);
        add: (Button new
            text: 'List';
            padding: 12;
            cornerRadius: 8;
            backgroundColor: '#00897B';
            foregroundColor: #white;
            onTap: [ dispatch value: #showList ];
            yourself);
        add: (Button new
            text: 'About';
            padding: 12;
            cornerRadius: 8;
            backgroundColor: '#00897B';
            foregroundColor: #white;
            onTap: [ dispatch value: #showAbout ];
            yourself);
        yourself
]

ErrandsApp >> screen: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ (model at: #screen) match: #{
        #detail -> [ self detailScreen: model dispatch: dispatch ].
        #about -> [ self aboutScreen: model dispatch: dispatch ].
        #_ -> [ self listScreen: model dispatch: dispatch ]
    }
]

ErrandsApp >> listScreen: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ Grid new
        columns: 1;
        rows: 4;
        columnWidths: '*';
        rowHeights: 'auto,auto,auto,*';
        spacing: 14;
        padding: 20;
        add: (Button new
            text: 'Menu';
            padding: 10;
            cornerRadius: 8;
            backgroundColor: '#00897B';
            foregroundColor: #white;
            onTap: [ dispatch value: #toggleMenu ];
            row: 0;
            yourself);
        add: (Label new
            text: 'Today';
            fontSize: 28;
            bold;
            color: '#102027';
            row: 1;
            yourself);
        add: (HorizontalStack new
            row: 2;
            spacing: 10;
            add: (TextField new
                text: ((model at: #draft) asString);
                placeholder: 'New errand';
                onChange: [ :val |
                    dispatch value: #{
                        #type -> #setDraft.
                        #value -> val
                    }
                ];
                onSubmit: [ dispatch value: #addItem ];
                yourself);
            add: (Button new
                cornerRadius: 8;
                text: 'Add Errand';
                padding: 12;
                backgroundColor: '#00897B';
                foregroundColor: #white;
                onTap: [ dispatch value: #addItem ];
                yourself);
            yourself);
        add: (ScrollView new
            row: 3;
            add: (self collectionView: (model at: #items) itemTemplate: [ :item |
                self itemRow: item dispatch: dispatch
            ]);
            yourself);
        yourself
]

"MAUI DataTemplate: how one errand looks."

ErrandsApp >> itemRow: item dispatch: dispatch [
    <protocol: 'ui-views'>
    | card highlighted |
    highlighted := item asString beginsWith: 'p'.
    card := Card new.
    highlighted ifTrue: [
        card
            alignment: #start;
            width: (Screen width / 2);
            backgroundColor: 'yellow'
    ] ifFalse: [
        card
            alignment: #stretch;
            backgroundColor: 'white'
    ].
    ^ card
        padding: 12;
        cornerRadius: 10;
        add: (HorizontalStack new
            spacing: 12;
            add: (Label new
                text: (item asString);
                fontSize: 17;
                color: '#102027';
                verticalAlignment: #center;
                yourself);
            add: (Button new
                text: 'Open';
                padding: 8;
                cornerRadius: 8;
                backgroundColor: '#00897B';
                foregroundColor: #white;
                onTap: [
                    dispatch value: #{
                        #type -> #openItem.
                        #value -> (item asString)
                    }
                ];
                yourself);
            yourself);
        yourself
]

ErrandsApp >> detailScreen: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 14;
        padding: 20;
        backgroundColor: '#FAFAFA';
        add: (Button new
            text: 'Back';
            padding: 10;
            cornerRadius: 8;
            backgroundColor: '#00897B';
            foregroundColor: #white;
            onTap: [ dispatch value: #back ];
            yourself);
        add: (Label new
            text: ((model at: #selected) asString);
            fontSize: 26;
            bold;
            color: '#102027';
            yourself);
        add: (Button new
            text: 'Mark done';
            padding: 12;
            cornerRadius: 8;
            backgroundColor: '#00897B';
            foregroundColor: #white;
            onTap: [ dispatch value: #markDone ];
            yourself);
        yourself
]

ErrandsApp >> aboutScreen: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 14;
        padding: 20;
        backgroundColor: '#FAFAFA';
        add: (Button new
            text: 'Menu';
            padding: 10;
            cornerRadius: 8;
            backgroundColor: '#00897B';
            foregroundColor: #white;
            onTap: [ dispatch value: #toggleMenu ];
            yourself);
        add: (Label new
            text: 'About';
            fontSize: 28;
            bold;
            color: '#102027';
            yourself);
        add: (Label new
            text: 'One Smalltalk file. Live on the desktop, Swift on iPhone, Kotlin on Android.';
            fontSize: 16;
            color: '#37474F';
            yourself);
        yourself
]

"MAUI CollectionView: one itemTemplate row per errand, stacked."

ErrandsApp >> collectionView: items itemTemplate: template [
    <protocol: 'ui-views'>
    ^ items inject: (VerticalStack new
        spacing: 8;
        padding: 8;
        backgroundColor: 'blue';
        cornerRadius: 10;
        yourself) into: [ :col :item |
        col add: (template value: item)
    ]
]
