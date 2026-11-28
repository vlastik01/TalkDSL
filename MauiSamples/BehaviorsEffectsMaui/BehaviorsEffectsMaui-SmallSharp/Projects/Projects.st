SmallSharpProject subclass: #BehaviorsEffectsMauiProject
    instanceVariableNames: ''
    classVariableNames: ''.

BehaviorsEffectsMauiProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'BehaviorsEffectsMaui'.
        #entryClass -> #BehaviorsEffectsMauiApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
