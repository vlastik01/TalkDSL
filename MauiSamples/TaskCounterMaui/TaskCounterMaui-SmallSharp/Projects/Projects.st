SmallSharpProject subclass: #TaskCounterMauiProject
    instanceVariableNames: ''
    classVariableNames: ''.

TaskCounterMauiProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'TaskCounterMaui'.
        #entryClass -> #TaskCounterMauiApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
