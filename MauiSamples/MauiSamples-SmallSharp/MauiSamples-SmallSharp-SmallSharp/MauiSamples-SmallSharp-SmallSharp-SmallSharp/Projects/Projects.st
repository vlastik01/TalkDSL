SmallSharpProject subclass: #MauiSamplesSmallSharpSmallSharpProject
    instanceVariableNames: ''
    classVariableNames: ''.

MauiSamplesSmallSharpSmallSharpProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'MauiSamplesSmallSharpSmallSharp'.
        #entryClass -> #MauiSamplesSmallSharpSmallSharpApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
