"Live / desktop fake. Platform files override this: Android Play, iOS Declared Age Range, Windows AgeSignalService."

Object subclass: #AgeSignalsNative
    instanceVariableNames: ''
    classVariableNames: ''.

AgeSignalsNative class >> checkAgeSignals [
    <protocol: 'native-shared'>
    "Matches MAUI UseFakeForTesting VERIFIED adult scenario for Live only."
    ^ #{
        #ok -> true.
        #declined -> false.
        #userStatus -> 'VERIFIED'.
        #minAge -> 18.
        #maxAge -> nil.
        #method -> 'GooglePlay'.
        #installId -> ''.
        #error -> ''.
        #source -> 'fake'
    }
]
