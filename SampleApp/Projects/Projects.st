TalkDSLProject subclass: #CounterMobileProject
    instanceVariableNames: ''
    classVariableNames: ''.

CounterMobileProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'CounterMobileApp'.
        #entryClass -> #CounterApp.
        #packages -> #( 'App' ).
        #targets -> #( #swift #kotlin #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]

TalkDSLProject subclass: #CheckoutSuiteProject
    instanceVariableNames: ''
    classVariableNames: ''.

CheckoutSuiteProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'CheckoutSuite'.
        #entryClass -> #CheckoutService.
        #packages -> #( 'App' ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( 'SwiftCryptoKitWrapper' 'KotlinSyncEngine' ).
        #assets -> #( 'receipt-logo.png' )
    }
]

TalkDSLProject subclass: #AsyncDemoProject
    instanceVariableNames: ''
    classVariableNames: ''.

AsyncDemoProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'AsyncDemoApp'.
        #entryClass -> #AsyncDemoApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]

TalkDSLProject subclass: #AsyncTimerProject
    instanceVariableNames: ''
    classVariableNames: ''.

AsyncTimerProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'AsyncTimerApp'.
        #entryClass -> #AsyncTimerApp.
        #packages -> #( ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
