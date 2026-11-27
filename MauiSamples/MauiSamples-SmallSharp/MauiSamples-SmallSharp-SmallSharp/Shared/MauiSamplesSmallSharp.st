SmalltalkMVUApp subclass: #MauiSamplesSmallSharpApp
    instanceVariableNames: ''
    classVariableNames: ''.

MauiSamplesSmallSharpApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #title -> 'Migrated MAUI App' }
]

MauiSamplesSmallSharpApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ msg match: #{
        #_ -> [ model ]
    }
]

MauiSamplesSmallSharpApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        padding: 20;
        add: (Label new text: (model at: #title); fontSize: 22; bold; yourself);
        yourself
]
