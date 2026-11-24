SmallSharpProject subclass: #TaskCounterMauiProject
    instanceVariableNames: ''
    classVariableNames: ''.

TaskCounterMauiProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'TaskCounterMaui'.
        #entryClass -> #TaskCounterMauiApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
