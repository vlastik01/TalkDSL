package com.smallsharp.generated

import java.net.URI
import java.net.http.HttpClient
import java.net.http.WebSocket
import java.util.concurrent.CompletableFuture
import java.util.concurrent.CompletionStage
import java.util.concurrent.CountDownLatch

object SmallSharpDevInspector {
    private var socket: WebSocket? = null
    @Volatile private var resumeLatch: CountDownLatch? = null

    fun connect(hostIp: String = "10.0.2.2", port: Int = 5199) {
        val client = HttpClient.newHttpClient()
        socket = client.newWebSocketBuilder()
            .buildAsync(URI.create("ws://$hostIp:$port/inspector"), object : WebSocket.Listener {
                override fun onText(webSocket: WebSocket, data: CharSequence, last: Boolean): CompletionStage<*> {
                    if (data.toString().contains("resume")) {
                        resumeLatch?.countDown()
                    }
                    webSocket.request(1)
                    return CompletableFuture.completedFuture(null)
                }
            }).join()
    }

    fun sendTransition(app: String, msg: String, modelSummary: String) {
        val escapedModel = modelSummary.replace("\"", "\\\"")
        socket?.sendText(
            """{"event":"mvu","app":"$app","msg":"$msg","model":"$escapedModel"}""",
            true
        )
    }

    fun halt(location: String, file: String, line: Int) {
        val latch = CountDownLatch(1)
        resumeLatch = latch
        socket?.sendText(
            """{"event":"halt","location":"$location","file":"$file","line":$line}""",
            true
        )
        latch.await()
    }
}
