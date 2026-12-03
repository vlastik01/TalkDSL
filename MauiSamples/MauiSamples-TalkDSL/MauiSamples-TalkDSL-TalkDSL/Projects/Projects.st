TalkDSLProject subclass: #MauiSamplesTalkDSLProject
    instanceVariableNames: ''
    classVariableNames: ''.

MauiSamplesTalkDSLProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'MauiSamplesTalkDSL'.
        #entryClass -> #MauiSamplesTalkDSLApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
