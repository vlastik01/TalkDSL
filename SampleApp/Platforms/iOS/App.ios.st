CheckoutService >> sealSessionToken: token [
    <protocol: 'native-ios'>
    | vault |
    vault := BiometricVault new.
    ^ vault sealSecret: token withSeed: 'device-key'
]
