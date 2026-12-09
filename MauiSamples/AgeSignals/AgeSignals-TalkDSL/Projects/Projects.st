TalkDSLProject subclass: #AgeSignalsProject
    instanceVariableNames: ''
    classVariableNames: ''.

AgeSignalsProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'AgeSignals'.
        #entryClass -> #AgeSignalsApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( 'identification_card.png' )
    }
]
