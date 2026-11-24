package com.smallsharp.sync

class OfflineSyncEngine(private val endpointUrl: String) {
    fun enqueueRecord(entityId: String, payloadJson: String): String {
        return "QUEUED[$entityId] -> $endpointUrl ($payloadJson)"
    }
}
