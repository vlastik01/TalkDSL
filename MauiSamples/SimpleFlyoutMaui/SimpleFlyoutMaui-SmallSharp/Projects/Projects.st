SmallSharpProject subclass: #SimpleFlyoutMauiProject
    instanceVariableNames: ''
    classVariableNames: ''.

SimpleFlyoutMauiProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'SimpleFlyoutMaui'.
        #entryClass -> #MigratedFlyoutApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
