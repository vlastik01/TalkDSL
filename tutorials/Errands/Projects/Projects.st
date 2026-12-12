TalkDSLProject subclass: #ErrandsProject
    instanceVariableNames: ''
    classVariableNames: ''.

ErrandsProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'Errands'.
        #entryClass -> #ErrandsApp.
        #packages -> #( 'Errands' ).
        #targets -> #( #swift #kotlin #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
