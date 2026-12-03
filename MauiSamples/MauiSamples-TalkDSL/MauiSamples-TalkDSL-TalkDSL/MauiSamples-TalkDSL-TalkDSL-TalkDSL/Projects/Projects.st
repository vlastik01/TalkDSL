TalkDSLProject subclass: #MauiSamplesTalkDSLTalkDSLProject
    instanceVariableNames: ''
    classVariableNames: ''.

MauiSamplesTalkDSLTalkDSLProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'MauiSamplesTalkDSLTalkDSL'.
        #entryClass -> #MauiSamplesTalkDSLTalkDSLApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
