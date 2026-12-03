SmallSharpProject subclass: #CommunityToolkitMauiSampleProject
    instanceVariableNames: ''
    classVariableNames: ''.

CommunityToolkitMauiSampleProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'CommunityToolkitMauiSample'.
        #entryClass -> #AppShellApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( 'shield.png' 'dotnet_bot.png' 'avatar_icon.png' )
    }
]
