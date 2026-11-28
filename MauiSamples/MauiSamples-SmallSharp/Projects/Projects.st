SmallSharpProject subclass: #FlyoutShellMauiProject
    instanceVariableNames: ''
    classVariableNames: ''.

FlyoutShellMauiProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'FlyoutShellMaui'.
        #entryClass -> #FlyoutShellMauiApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
