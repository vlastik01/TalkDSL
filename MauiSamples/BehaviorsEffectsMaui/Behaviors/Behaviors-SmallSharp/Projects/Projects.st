SmallSharpProject subclass: #BehaviorsProject
    instanceVariableNames: ''
    classVariableNames: ''.

BehaviorsProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'Behaviors'.
        #entryClass -> #BehaviorsApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
