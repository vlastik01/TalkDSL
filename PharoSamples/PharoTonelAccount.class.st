"Exported directly from Pharo 12 in Tonel format (.class.st).
Use 'File In Pharo (.st/.cs)...' in SmalltalkBrowser or:
dotnet run --project src/St2Native.Cli -- filein SampleApp PharoSamples/PharoTonelAccount.class.st"
Class {
    #name : #PharoBankAccount,
    #superclass : #Object,
    #instVars : [ 'owner', 'balance', 'transactions' ],
    #category : #'Finance-Domain'
}

{ #category : #initialization }
PharoBankAccount >> initialize [
    balance := 0.
    transactions := OrderedCollection new.
]

{ #category : #accessing }
PharoBankAccount >> owner: aName [
    owner := aName.
]

{ #category : #accessing }
PharoBankAccount >> balance [
    ^ balance
]

{ #category : #operations }
PharoBankAccount >> deposit: amount [
    balance := balance + amount.
    transactions add: amount.
    ^ balance
]

{ #category : #operations }
PharoBankAccount >> totalDeposits [
    ^ transactions inject: 0 into: [ :acc :each | acc + each ]
]
