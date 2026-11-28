SmallSharpProject subclass: #MauiSamplesSmallSharpProject
    instanceVariableNames: ''
    classVariableNames: ''.

MauiSamplesSmallSharpProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'MauiSamplesSmallSharp'.
        #entryClass -> #MauiSamplesSmallSharpApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
