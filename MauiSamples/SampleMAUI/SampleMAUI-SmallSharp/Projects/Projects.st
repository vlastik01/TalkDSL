SmallSharpProject subclass: #CommunityToolkitMauiSampleProject
    instanceVariableNames: ''
    classVariableNames: ''.

CommunityToolkitMauiSampleProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'CommunityToolkitMauiSample'.
        #entryClass -> #AppThemePageApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
