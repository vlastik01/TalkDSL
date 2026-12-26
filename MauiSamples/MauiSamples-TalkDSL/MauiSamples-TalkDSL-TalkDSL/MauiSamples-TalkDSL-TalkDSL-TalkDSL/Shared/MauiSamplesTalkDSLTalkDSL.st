SmalltalkMVUApp subclass: #MauiSamplesTalkDSLTalkDSLApp
    instanceVariableNames: ''
    classVariableNames: ''.

MauiSamplesTalkDSLTalkDSLApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #title -> 'Migrated MAUI App' }
]

MauiSamplesTalkDSLTalkDSLApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ msg match: #{ #_ -> [ model ] }
]

MauiSamplesTalkDSLTalkDSLApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 12;
        padding: 20;
        add: (Label new
            text: (model at: #title);
            fontSize: 22;
            bold;
            yourself);
        yourself
]
