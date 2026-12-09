"Live / desktop fake — Android Platforms override calls Play Age Signals."
Object subclass: #AgeSignalsNative
    instanceVariableNames: ''
    classVariableNames: ''.

AgeSignalsNative class >> checkAgeSignals [
    <protocol: 'native-shared'>
    "Matches MAUI UseFakeForTesting VERIFIED adult scenario for Live / non-Android hosts."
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
