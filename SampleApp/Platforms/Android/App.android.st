CheckoutService >> syncOrderAndroid: uid [
    <protocol: 'native-android'>
    | engine |
    engine := OfflineSyncEngine new.
    ^ engine enqueueId: uid payload: '{"platform":"android"}'
]
