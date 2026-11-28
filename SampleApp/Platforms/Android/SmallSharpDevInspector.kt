package com.smallsharp.generated

import java.net.URI
import java.net.http.HttpClient
import java.net.http.WebSocket
import java.util.concurrent.CompletableFuture
import java.util.concurrent.CompletionStage
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

/**
 * Android / JVM halt bridge back to SmalltalkBrowser (:5199/inspector).
 * Call [connect] once at process start (emulator host loopback is 10.0.2.2).
 * [halt] is a no-op when disconnected so missing connect never ANRs the app.
 */
object SmallSharpDevInspector {
    private var socket: WebSocket? = null
    @Volatile private var resumeLatch: CountDownLatch? = null

    fun connect(hostIp: String = "10.0.2.2", port: Int = 5199) {
        try {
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
            System.err.println("SmallSharpDevInspector: connected to ws://$hostIp:$port/inspector")
        } catch (ex: Exception) {
            socket = null
            System.err.println("SmallSharpDevInspector: connect failed ($hostIp:$port) — ${ex.message}")
        }
    }

    fun sendTransition(app: String, msg: String, modelSummary: String) {
        val escapedModel = modelSummary.replace("\"", "\\\"")
        socket?.sendText(
            """{"event":"mvu","app":"$app","msg":"$msg","model":"$escapedModel"}""",
            true
        )
    }

    fun halt(location: String, file: String, line: Int) {
        val sock = socket
        if (sock == null) {
            System.err.println("SmallSharpDevInspector: not connected; ignoring halt at $location ($file:$line)")
            return
        }
        val latch = CountDownLatch(1)
        resumeLatch = latch
        sock.sendText(
            """{"event":"halt","location":"$location","file":"$file","line":$line}""",
            true
        )
        if (!latch.await(10, TimeUnit.MINUTES)) {
            System.err.println("SmallSharpDevInspector: resume timed out at $location ($file:$line)")
        }
    }
}
