package com.countermobileapp.app

import java.net.URI
import java.net.http.HttpClient
import java.net.http.HttpRequest
import java.net.http.HttpResponse
import java.time.Duration
import java.util.UUID
import java.util.concurrent.CancellationException
import java.util.concurrent.CompletableFuture
import java.util.concurrent.CompletionException
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import java.util.concurrent.ScheduledExecutorService
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Button
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

import com.talkdsl.sync.OfflineSyncEngine

// App runtime helpers
data class Named(val name: String) {
    override fun toString(): String = "#$name"
}

/** Named factory for constructing a page/class by reference. */
class ClassRef(val name: String, val create: () -> Any?)

open class AppObject {
    open fun identity(): Any? = this
}
open class MvuApp : AppObject() {
    open fun init(): Any? = ssDict(emptyList())
    open fun updateModel(msg: Any?, model: Any?): Any? = model
    open fun viewDispatch(model: Any?, dispatch: Any?): Any? = Widget("VerticalStack")
    open fun subscriptions(model: Any?): Any? = AppSub.None
    open fun usesComposeView(): Boolean = false
    @Composable
    open fun ComposeView(model: Any?, dispatch: Any?) {
    }
}
class Widget(val kind: String) {
    val props: MutableMap<String, Any?> = linkedMapOf()
    val children: MutableList<Widget> = mutableListOf()

    fun prop(key: String): Any? = ssResolveIdiomValue(props[key])
    fun stringProp(key: String, default: String = ""): String =
        prop(key)?.let { ssAsString(it) } ?: default
    fun doubleProp(key: String, default: Double = 0.0): Double =
        prop(key)?.let { ssDouble(it) } ?: default
    fun boolProp(key: String): Boolean = ssBool(prop(key))
    fun colorProp(key: String): ArgbColor? = ssColor(prop(key))

    override fun toString(): String = "a $kind(children: ${children.size})"
}

data class ArgbColor(val argb: Long)

/**
 * Live Avalonia resolves `{AppThemeBinding Light=…, Dark=…}` via userAppTheme.
 * Compose/Android set [isDark] from the root `userAppTheme:` prop so ssColor matches Live.
 */
object ThemeState {
    @Volatile
    var isDark: Boolean = false
}

/** Compact-width phone heuristic for layout. */
object Idiom {
    @Volatile
    var isPhone: Boolean = false
}

fun ssResolveIdiomValue(value: Any?): Any? {
    if (value !is String || !value.contains("OnIdiom", ignoreCase = true)) return value
    val body = Regex("(?i)\\{\\s*OnIdiom\\s*(.*)\\}").find(value.trim().trim('\'', '"'))?.groupValues?.get(1)
        ?: return value
    val args = linkedMapOf<String, String>()
    val named = Regex("(?i)(Phone|Tablet|Desktop|Default|TV|Watch)\\s*=\\s*('[^']*'|\"[^\"]*\"|\\{[^{}]*\\}|[^,\\s]+)")
    for (match in named.findAll(body)) {
        var picked = match.groupValues[2].trim()
        if (picked.length >= 2 && ((picked.startsWith("'") && picked.endsWith("'")) || (picked.startsWith("\"") && picked.endsWith("\""))))
            picked = picked.substring(1, picked.length - 1)
        args[match.groupValues[1].lowercase()] = picked
    }
    val chosen = (if (Idiom.isPhone)
        args["phone"] ?: args["default"] ?: args["desktop"]
    else
        args["desktop"] ?: args["default"] ?: args["tablet"] ?: args["phone"])
        ?: return value
    return when {
        chosen.equals("true", ignoreCase = true) -> true
        chosen.equals("false", ignoreCase = true) -> false
        !chosen.contains(',') && !chosen.contains('*') && !chosen.contains(' ') ->
            chosen.toDoubleOrNull() ?: chosen
        else -> chosen
    }
}

/** Pick Light/Dark/Default from MAUI AppThemeBinding markup (parity with AppThemeBindingResolver). */
fun ssResolveAppThemeBinding(raw: String, isDark: Boolean = ThemeState.isDark): String {
    val trimmed = raw.trim().trim('\'', '"')
    // Use escaped Regex strings (not Kotlin raw strings) — this block is inside a C# raw string.
    val marker = Regex("(?i)\\{\\s*(?:mct:)?AppThemeBinding\\s*(.*)\\}\\s*")
    val m = marker.matchEntire(trimmed) ?: return trimmed
    val body = m.groupValues.getOrNull(1) ?: return trimmed
    val argRe = Regex("(?i)(Light|Dark|Default)\\s*=\\s*(\\{[^{}]*\\}|[^\\{\\},]+)")
    var light: String? = null
    var dark: String? = null
    var def: String? = null
    for (arg in argRe.findAll(body)) {
        val name = arg.groupValues[1]
        val value = arg.groupValues[2].trim()
        when (name.lowercase()) {
            "light" -> light = value
            "dark" -> dark = value
            "default" -> def = value
        }
    }
    val picked = if (isDark) (dark ?: def ?: light) else (light ?: def ?: dark)
    return picked?.trim()?.takeIf { it.isNotEmpty() } ?: trimmed
}

fun ssColor(value: Any?): ArgbColor? {
    if (value == null) return null
    var raw = ((value as? Named)?.name ?: ssAsString(value)).trim()
    if (raw.contains("AppThemeBinding", ignoreCase = true))
        raw = ssResolveAppThemeBinding(raw)
    return when (raw.lowercase()) {
        "blue" -> ArgbColor(0xFF007AFF)
        "red" -> ArgbColor(0xFFFF3B30)
        "green" -> ArgbColor(0xFF34C759)
        "yellow" -> ArgbColor(0xFFFFCC00)
        "orange" -> ArgbColor(0xFFFF9500)
        "purple" -> ArgbColor(0xFFAF52DE)
        "pink" -> ArgbColor(0xFFFF2D55)
        "gray", "grey" -> ArgbColor(0xFF8E8E93)
        "white" -> ArgbColor(0xFFFFFFFF)
        "black" -> ArgbColor(0xFF000000)
        "clear", "transparent" -> ArgbColor(0x00000000)
        "cyan" -> ArgbColor(0xFF32ADE6)
        "teal" -> ArgbColor(0xFF30B0C7)
        "indigo" -> ArgbColor(0xFF5856D6)
        "mint" -> ArgbColor(0xFF00C7BE)
        "brown" -> ArgbColor(0xFFA2845E)
        else -> {
            val hex = if (raw.startsWith("#")) raw.drop(1) else raw
            when (hex.length) {
                6 -> hex.toLongOrNull(16)?.let { ArgbColor(0xFF000000L or it) }
                8 -> hex.toLongOrNull(16)?.let { ArgbColor(it) }
                else -> null
            }
        }
    }
}

class AppTaskException(val errorValue: Any?) : RuntimeException(ssAsString(errorValue))

object AsyncPools {
    val scheduler: ScheduledExecutorService = Executors.newScheduledThreadPool(2) { r ->
        Thread(r, "app-scheduler").apply { isDaemon = true }
    }
    val workers = Executors.newCachedThreadPool { r ->
        Thread(r, "app-worker").apply { isDaemon = true }
    }
    val httpClient: HttpClient = HttpClient.newBuilder()
        .connectTimeout(Duration.ofSeconds(15))
        .followRedirects(HttpClient.Redirect.NORMAL)
        .build()
}

class AppTask(val future: CompletableFuture<Any?>) {
    fun then(block: Any?): AppTask {
        val next = future.thenComposeAsync({ value ->
            val res = ssCallBlock(block, value)
            if (res is AppTask) res.future
            else CompletableFuture.completedFuture(res)
        }, AsyncPools.workers)
        return AppTask(next)
    }

    fun catchError(errorBlock: Any?): AppTask {
        val result = CompletableFuture<Any?>()
        future.whenCompleteAsync({ value, ex ->
            if (ex == null) {
                result.complete(value)
            } else {
                val root = unwrapThrowable(ex)
                if (root is CancellationException) {
                    result.cancel(true)
                } else {
                    try {
                        val recovered = ssCallBlock(errorBlock, extractErrorValue(root))
                        if (recovered is AppTask) {
                            recovered.future.whenComplete { v2, e2 ->
                                if (e2 == null) result.complete(v2) else result.completeExceptionally(e2)
                            }
                        } else {
                            result.complete(recovered)
                        }
                    } catch (t: Throwable) {
                        result.completeExceptionally(t)
                    }
                }
            }
        }, AsyncPools.workers)
        return AppTask(result)
    }

    fun finallyDo(cleanupBlock: Any?): AppTask {
        val result = CompletableFuture<Any?>()
        future.whenCompleteAsync({ value, ex ->
            try {
                ssCallBlock(cleanupBlock)
            } catch (cleanupEx: Throwable) {
                result.completeExceptionally(cleanupEx)
                return@whenCompleteAsync
            }
            if (ex == null) result.complete(value)
            else result.completeExceptionally(ex)
        }, AsyncPools.workers)
        return AppTask(result)
    }

    fun cancel() {
        future.cancel(true)
    }

    fun awaitValue(): Any? {
        return try {
            future.join()
        } catch (ex: CompletionException) {
            val root = unwrapThrowable(ex)
            throw RuntimeException(ssAsString(extractErrorValue(root)), root)
        }
    }

    override fun toString(): String = when {
        future.isCancelled -> "a Task(cancelled)"
        future.isCompletedExceptionally -> "a Task(rejected)"
        future.isDone -> "a Task(resolved)"
        else -> "a Task(pending)"
    }

    companion object {
        fun resolved(value: Any?): AppTask = AppTask(CompletableFuture.completedFuture(value))

        fun rejected(error: Any?): AppTask {
            val f = CompletableFuture<Any?>()
            f.completeExceptionally(AppTaskException(error))
            return AppTask(f)
        }

        fun delay(ms: Any?): AppTask {
            val delayMs = maxOf(0L, ssInt(ms).toLong())
            val f = CompletableFuture<Any?>()
            val scheduled = AsyncPools.scheduler.schedule({ f.complete(null) }, delayMs, TimeUnit.MILLISECONDS)
            f.whenComplete { _, _ -> if (f.isCancelled) scheduled.cancel(false) }
            return AppTask(f)
        }

        fun run(block: Any?): AppTask {
            val f = CompletableFuture.supplyAsync({ ssCallBlock(block) }, AsyncPools.workers)
            return AppTask(f)
        }

        fun all(items: Any?): AppTask {
            val list = ssCoerceList(items)
            val futures = list.map { it ->
                if (it is AppTask) it.future else CompletableFuture.completedFuture(it)
            }
            val combined = CompletableFuture.allOf(*futures.toTypedArray()).thenApply {
                futures.map { it.join() }
            }
            return AppTask(combined.thenApply { it as Any? })
        }

        fun unwrapThrowable(ex: Throwable): Throwable {
            var cur = ex
            while (cur is CompletionException && cur.cause != null) cur = cur.cause!!
            return cur
        }

        fun extractErrorValue(ex: Throwable): Any? {
            val root = unwrapThrowable(ex)
            return if (root is AppTaskException) (root.errorValue ?: root.message) else (root.message ?: root.toString())
        }
    }
}

object HttpBridge {
    fun get(urlObj: Any?): AppTask {
        val url = ssAsString(urlObj)
        return try {
            val req = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(15))
                .GET()
                .build()
            val fut = AsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofString())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw AppTaskException("HTTP ${resp.statusCode()} ($url)")
                    }
                    resp.body()
                }
            AppTask(fut)
        } catch (ex: Throwable) {
            AppTask.rejected(ex.message ?: ex.toString())
        }
    }

    fun getBytes(urlObj: Any?): AppTask {
        val url = ssAsString(urlObj)
        return try {
            val req = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(15))
                .GET()
                .build()
            val fut = AsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofByteArray())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw AppTaskException("HTTP ${resp.statusCode()} ($url)")
                    }
                    java.util.Base64.getEncoder().encodeToString(resp.body())
                }
            AppTask(fut)
        } catch (ex: Throwable) {
            AppTask.rejected(ex.message ?: ex.toString())
        }
    }

    fun post(urlObj: Any?, headersObj: Any?, bodyObj: Any?): AppTask {
        val url = ssAsString(urlObj)
        val body = ssAsString(bodyObj)
        return try {
            val builder = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(90))
                .header("Content-Type", "application/json")
            if (headersObj is Map<*, *>) {
                for ((k, v) in headersObj) {
                    val name = ssAsString(k)
                    if (name.equals("Content-Type", ignoreCase = true)) continue
                    builder.header(name, ssAsString(v))
                }
            }
            val req = builder.POST(HttpRequest.BodyPublishers.ofString(body)).build()
            val fut = AsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofString())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw AppTaskException("HTTP ${resp.statusCode()} ${resp.body()}")
                    }
                    resp.body()
                }
            AppTask(fut)
        } catch (ex: Throwable) {
            AppTask.rejected(ex.message ?: ex.toString())
        }
    }
}

sealed class AppCmd {
    object None : AppCmd() { override fun toString() = "Cmd none" }
    data class OfMsg(val msg: Any?) : AppCmd()
    data class Delay(val ms: Long, val key: String?, val msg: Any?) : AppCmd()
    data class Batch(val cmds: List<AppCmd>) : AppCmd()
    data class Cancel(val key: String) : AppCmd()
    data class Animate(val key: String) : AppCmd()
    data class Swipe(val key: String, val position: Int) : AppCmd()
    data class RunTask(val task: AppTask, val key: String?, val onSuccess: Any?, val onError: Any?) : AppCmd()
    data class RunBlock(val work: Any?, val key: String?, val onSuccess: Any?, val onError: Any?) : AppCmd()

    companion object {
        fun ofMsg(msg: Any?): AppCmd = OfMsg(msg)
        fun delay(ms: Any?, msg: Any?, key: Any? = null): AppCmd =
            Delay(maxOf(0L, ssInt(ms).toLong()), key?.let { ssKeyString(it) }, msg)
        fun run(work: Any?, onSuccess: Any?, onError: Any?, key: Any? = null): AppCmd =
            RunBlock(work, key?.let { ssKeyString(it) }, onSuccess, onError)
        fun batch(items: Any?): AppCmd {
            val cmds = ssCoerceList(items).filterIsInstance<AppCmd>().filter { it !== None }
            return if (cmds.isEmpty()) None else Batch(cmds)
        }
        fun cancel(key: Any?): AppCmd = Cancel(ssKeyString(key))
        fun animate(key: Any?): AppCmd = Animate(ssKeyString(key))
        fun swipe(key: Any?, position: Any?): AppCmd = Swipe(ssKeyString(key), ssInt(position))
    }
}

/**
 * Host chrome for `Cmd animate:` — Compose/Live set [handler] to play `animationKey:` targets.
 * Placed after AppCmd so Android HTTP rewrite (HttpBridge → sealed class AppCmd) keeps it.
 * Default is a no-op so JVM Swing targets stay quiet.
 */
object AnimateHook {
    @Volatile
    var handler: ((String) -> Unit)? = null

    fun request(key: String) {
        if (key.isBlank()) return
        handler?.invoke(key)
    }
}

/** Host chrome for `Cmd swipe:to:` — scrub keyed carousel like a finger swipe. */
object SwipeHook {
    @Volatile
    var handler: ((String, Int) -> Unit)? = null

    fun request(key: String, position: Int) {
        if (key.isBlank()) return
        handler?.invoke(key, position)
    }
}

sealed class AppSub {
    object None : AppSub() { override fun toString() = "Sub none" }
    data class Batch(val subs: List<AppSub>) : AppSub()
    data class Every(val key: String, val ms: Long, val msg: Any?) : AppSub()

    fun flattenByKey(): Map<String, Every> {
        val acc = linkedMapOf<String, Every>()
        fun collect(s: AppSub) {
            when (s) {
                is None -> return
                is Every -> acc[s.key] = s
                is Batch -> s.subs.forEach { collect(it) }
            }
        }
        collect(this)
        return acc
    }

    companion object {
        fun every(key: Any?, ms: Any?, msg: Any?): AppSub {
            val rawKey = ssKeyString(key)
            val k = if (rawKey.isBlank()) "__sub_every" else rawKey
            return Every(k, maxOf(10L, ssInt(ms).toLong()), msg)
        }
        fun batch(items: Any?): AppSub {
            val subs = ssCoerceList(items).filterIsInstance<AppSub>().filter { it !== None }
            return if (subs.isEmpty()) None else Batch(subs)
        }
    }
}

data class ModelTransition(val model: Any?, val cmd: AppCmd) {
    companion object {
        fun unwrap(value: Any?): Pair<Any?, AppCmd> =
            if (value is ModelTransition) Pair(value.model, value.cmd) else Pair(value, AppCmd.None)
    }
}

fun ssWithCmd(model: Any?, cmd: Any?): ModelTransition =
    ModelTransition(model, cmd as? AppCmd ?: AppCmd.None)

fun ssTaskThen(task: Any?, fn: Any?): AppTask =
    ((task as? AppTask) ?: AppTask.resolved(task)).then(fn)

fun ssTaskCatch(task: Any?, fn: Any?): AppTask =
    ((task as? AppTask) ?: AppTask.resolved(task)).catchError(fn)

fun ssTaskFinally(task: Any?, fn: Any?): AppTask =
    ((task as? AppTask) ?: AppTask.resolved(task)).finallyDo(fn)

fun ssTaskCancel(task: Any?): Any? {
    if (task is AppTask) task.cancel()
    return task
}

fun ssTaskAwait(task: Any?): Any? =
    if (task is AppTask) task.awaitValue() else task

fun ssTaskToCmd(task: Any?, key: Any?, onSuccess: Any?, onError: Any?): AppCmd {
    val t = (task as? AppTask) ?: AppTask.resolved(task)
    val keyStr = key?.let { ssKeyString(it) }
    return AppCmd.RunTask(t, keyStr, onSuccess, onError)
}

class MvuStore(private val app: MvuApp) {
    private data class ActiveSubEntry(val ms: Long, val msgSig: String, val cancel: () -> Unit)

    private val lock = Any()
    private val disposed = AtomicBoolean(false)
    private val activeCmds = ConcurrentHashMap<String, () -> Unit>()
    private val activeSubs = ConcurrentHashMap<String, ActiveSubEntry>()
    private val listeners = mutableListOf<(Any?, Widget?) -> Unit>()

    var model: Any? = null
        private set

    init {
        val (initModel, initCmd) = ModelTransition.unwrap(app.init())
        model = initModel
        reconcileSubscriptions(app.subscriptions(initModel))
        execute(initCmd)
    }

    fun subscribe(listener: (Any?, Widget?) -> Unit): () -> Unit {
        synchronized(lock) { listeners.add(listener) }
        return { synchronized(lock) { listeners.remove(listener) } }
    }

    fun dispatch(msg: Any?) {
        if (disposed.get()) return
        val nextCmd: AppCmd
        val nextSub: Any?
        val snapshotModel: Any?
        val snapshotListeners: List<(Any?, Widget?) -> Unit>
        val tree: Widget?
        synchronized(lock) {
            if (disposed.get()) return
            val (m, c) = ModelTransition.unwrap(app.updateModel(msg, model))
            model = m
            nextCmd = c
            nextSub = app.subscriptions(model)
            snapshotModel = model
            tree = render()
            snapshotListeners = listeners.toList()
        }
        reconcileSubscriptions(nextSub)
        // Queue Cmd animate: before listeners flush the tree so AnimChrome can consume
        // the pending key on the same frame (NavigationPage slide).
        if (nextCmd is AppCmd.Animate) {
            execute(nextCmd)
            for (listener in snapshotListeners) {
                listener(snapshotModel, tree)
            }
        } else {
            for (listener in snapshotListeners) {
                listener(snapshotModel, tree)
            }
            execute(nextCmd)
        }
    }

    fun reconcileSubscriptions(rawSub: Any?) {
        if (disposed.get()) return
        val sub = rawSub as? AppSub ?: AppSub.None
        val desired = sub.flattenByKey()

        val existingKeys = activeSubs.keys.toList()
        for (key in existingKeys) {
            if (!desired.containsKey(key)) {
                activeSubs.remove(key)?.cancel?.invoke()
            }
        }

        for ((key, spec) in desired) {
            val sig = ssAsString(spec.msg)
            val current = activeSubs[key]
            if (current != null && current.ms == spec.ms && current.msgSig == sig) {
                continue
            }
            activeSubs.remove(key)?.cancel?.invoke()
            val cancelled = AtomicBoolean(false)
            val future = AsyncPools.scheduler.scheduleAtFixedRate({
                if (!cancelled.get() && !disposed.get()) {
                    dispatch(spec.msg)
                }
            }, spec.ms, spec.ms, TimeUnit.MILLISECONDS)
            activeSubs[key] = ActiveSubEntry(spec.ms, sig) {
                cancelled.set(true)
                future.cancel(false)
            }
        }
    }

    fun execute(cmd: AppCmd) {
        if (disposed.get() || cmd === AppCmd.None) return
        when (cmd) {
            is AppCmd.None -> return
            is AppCmd.OfMsg -> AsyncPools.workers.submit { dispatch(cmd.msg) }
            is AppCmd.Batch -> cmd.cmds.forEach { execute(it) }
            is AppCmd.Cancel -> activeCmds.remove(cmd.key)?.invoke()
            is AppCmd.Animate -> AnimateHook.request(cmd.key)
            is AppCmd.Swipe -> SwipeHook.request(cmd.key, cmd.position)
            is AppCmd.Delay -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                var cancelAction: () -> Unit = {}
                val scheduled = AsyncPools.scheduler.schedule({
                    activeCmds.remove(trackKey, cancelAction)
                    if (!cancelled.get() && !disposed.get()) {
                        dispatch(cmd.msg)
                    }
                }, cmd.ms, TimeUnit.MILLISECONDS)
                cancelAction = {
                    cancelled.set(true)
                    scheduled.cancel(false)
                }
                if (cmd.key != null) activeCmds.put(cmd.key, cancelAction)?.invoke()
                else activeCmds[trackKey] = cancelAction
            }
            is AppCmd.RunBlock -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                var cancelAction: () -> Unit = {}
                val submitted = AsyncPools.workers.submit {
                    try {
                        if (cancelled.get() || disposed.get()) return@submit
                        val value = ssCallBlock(cmd.work)
                        if (!cancelled.get() && !disposed.get() && cmd.onSuccess != null) {
                            val nextMsg = ssCallBlock(cmd.onSuccess, value)
                            if (!cancelled.get() && !disposed.get() && nextMsg != null) dispatch(nextMsg)
                        }
                    } catch (ex: Throwable) {
                        val root = AppTask.unwrapThrowable(ex)
                        if (root !is CancellationException && !cancelled.get() && !disposed.get() && cmd.onError != null) {
                            val errMsg = ssCallBlock(cmd.onError, AppTask.extractErrorValue(root))
                            if (!cancelled.get() && !disposed.get() && errMsg != null) dispatch(errMsg)
                        }
                    } finally {
                        activeCmds.remove(trackKey, cancelAction)
                    }
                }
                cancelAction = {
                    cancelled.set(true)
                    submitted.cancel(true)
                }
                if (cmd.key != null) activeCmds.put(cmd.key, cancelAction)?.invoke()
                else activeCmds[trackKey] = cancelAction
            }
            is AppCmd.RunTask -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                val cancelAction: () -> Unit = {
                    cancelled.set(true)
                    cmd.task.cancel()
                }
                if (cmd.key != null) activeCmds.put(cmd.key, cancelAction)?.invoke()
                else activeCmds[trackKey] = cancelAction

                cmd.task.future.whenCompleteAsync({ value, ex ->
                    activeCmds.remove(trackKey, cancelAction)
                    if (cancelled.get() || disposed.get()) return@whenCompleteAsync
                    if (ex == null) {
                        if (cmd.onSuccess != null) {
                            val nextMsg = ssCallBlock(cmd.onSuccess, value)
                            if (!cancelled.get() && !disposed.get() && nextMsg != null) dispatch(nextMsg)
                        }
                    } else {
                        val root = AppTask.unwrapThrowable(ex)
                        if (root !is CancellationException && cmd.onError != null) {
                            val errMsg = ssCallBlock(cmd.onError, AppTask.extractErrorValue(root))
                            if (!cancelled.get() && !disposed.get() && errMsg != null) dispatch(errMsg)
                        }
                    }
                }, AsyncPools.workers)
            }
        }
    }

    fun render(): Widget? {
        val dispatcher: (Any?) -> Any? = { msg ->
            dispatch(msg)
            null
        }
        return app.viewDispatch(model, dispatcher) as? Widget
    }

    fun dispose() {
        if (!disposed.compareAndSet(false, true)) return
        val pending = activeCmds.keys.toList()
        for (k in pending) {
            activeCmds.remove(k)?.invoke()
        }
        val subs = activeSubs.keys.toList()
        for (k in subs) {
            activeSubs.remove(k)?.cancel?.invoke()
        }
    }
}

fun ssWidgetProp(target: Any?, key: String, value: Any?): Any? {
    if (target is Widget) {
        target.props[key] = value
        return target
    }
    return target
}

fun ssWidgetFlag(target: Any?, flag: String): Any? {
    if (target is Widget) {
        target.props[flag] = true
        return target
    }
    return target
}

fun ssWidgetAdd(target: Any?, child: Any?): Any? {
    if (target is Widget && child is Widget) {
        target.children.add(child)
        return target
    }
    return target
}

fun ssWidgetSetChild(target: Any?, index: Int, child: Any?): Any? {
    if (target is Widget && child is Widget) {
        while (target.children.size <= index) {
            target.children.add(Widget(""))
        }
        target.children[index] = child
        return target
    }
    return target
}

fun ssDict(pairs: List<Pair<Any?, Any?>>): Map<String, Any?> {
    val result = linkedMapOf<String, Any?>()
    for ((k, v) in pairs) {
        result[ssKeyString(k)] = v
    }
    return result
}

fun ssKeyString(key: Any?): String = when (key) {
    is Named -> key.name
    is String -> key
    else -> ssAsString(key)
}

fun ssAt(collection: Any?, key: Any?): Any? {
    if (collection is Map<*, *>) {
        return collection[ssKeyString(key)]
    }
    if (collection is List<*>) {
        val idx = ssInt(key) - 1
        if (idx in collection.indices) return collection[idx]
    }
    return null
}

fun ssAtPut(target: Any?, key: Any?, value: Any?): Any? {
    val map = target as? MutableMap<Any?, Any?> ?: return value
    map[ssKeyString(key)] = value
    return value
}

fun ssNot(value: Any?): Boolean = !ssBool(value)

fun ssSend(target: Any?, name: String, vararg args: Any?): Any? {
    if (name == "not" && args.isEmpty()) return ssNot(target)
    if (name == "to" && args.size == 1 && target is Number) {
        val lo = ssInt(target)
        val hi = ssInt(args[0])
        return if (lo <= hi) (lo..hi).toList() else emptyList<Any?>()
    }
    if (name == "atRandom" && args.isEmpty() && target is List<*>) {
        return if (target.isEmpty()) null else target[kotlin.random.Random.nextInt(target.size)]
    }
    if (name == "inGroupsOf" && args.size == 1 && target is List<*>) {
        return ssInGroupsOf(target, args[0])
    }
    if (name == "new" && args.isEmpty() && target is ClassRef) return target.create()
    // Class-side messages: `Anim slideInFromRight` → Companion.slideInFromRight()
    // leaving NavigationPage animate: nil and skipping the slide entirely).
    if (target is ClassRef) {
        val probe = target.create() ?: return null
        try {
            val companionField = probe.javaClass.getDeclaredField("Companion")
            companionField.isAccessible = true
            val companion = companionField.get(null)
            val classMethod = companion?.javaClass?.methods?.firstOrNull {
                it.name == name && it.parameterCount == args.size
            }
            if (classMethod != null) return classMethod.invoke(companion, *args)
        } catch (_: Throwable) {
        }
        return null
    }
    if (target == null) return null
    // Without this, DockPanel never gets fillHeight and ScrollView measures with Infinity → crash.
    if (target is Widget) {
        val method = target.javaClass.methods.firstOrNull { it.name == name && it.parameterCount == args.size }
        if (method != null) return method.invoke(target, *args)
        when (args.size) {
            0 -> target.props[name] = true
            1 -> target.props[name] = args[0]
            else -> return target
        }
        return target
    }
    val method = target.javaClass.methods.firstOrNull { it.name == name && it.parameterCount == args.size }
        ?: return null
    return method.invoke(target, *args)
}

fun ssAtPutImmutable(collection: Any?, key: Any?, value: Any?): Map<String, Any?> {
    val copy = linkedMapOf<String, Any?>()
    if (collection is Map<*, *>) {
        for ((k, v) in collection) {
            copy[ssKeyString(k)] = v
        }
    }
    copy[ssKeyString(key)] = value
    return copy
}

fun ssAddImmutable(collection: Any?, item: Any?): List<Any?> {
    val copy = mutableListOf<Any?>()
    if (collection is List<*>) copy.addAll(collection)
    copy.add(item)
    return copy
}

fun ssRemoveAtImmutable(collection: Any?, index: Any?): List<Any?> {
    val copy = mutableListOf<Any?>()
    if (collection is List<*>) copy.addAll(collection)
    val idx = ssInt(index) - 1
    if (idx in copy.indices) copy.removeAt(idx)
    return copy
}

fun ssSize(collection: Any?): Int = when (collection) {
    is List<*> -> collection.size
    is Map<*, *> -> collection.size
    is String -> collection.length
    else -> 0
}

fun ssInt(value: Any?): Int = when (value) {
    is Int -> value
    is Long -> value.toInt()
    is Double -> value.toInt()
    is Float -> value.toInt()
    is Number -> value.toInt()
    is String -> value.toIntOrNull() ?: 0
    else -> 0
}

fun ssDouble(value: Any?): Double = when (value) {
    is Double -> value
    is Float -> value.toDouble()
    is Int -> value.toDouble()
    is Long -> value.toDouble()
    is Number -> value.toDouble()
    is String -> value.toDoubleOrNull() ?: 0.0
    else -> 0.0
}

fun ssBool(value: Any?): Boolean = value as? Boolean ?: false

fun ssAsString(value: Any?): String = when (value) {
    null -> "nil"
    is String -> value
    // Live `StSymbol asString` returns the bare name — not `#name` (toString).
    // Page ids like #page1 must compare equal to 'page1' in NavigationPage samples.
    is Named -> value.name
    is Int -> value.toString()
    is Double -> if (value % 1.0 == 0.0 && value.isFinite()) value.toLong().toString() else value.toString()
    is Boolean -> if (value) "true" else "false"
    else -> value.toString()
}

/** BugSweeper timer label "m:ss" → next second (capped at 99:59). */
fun ssBugTimerNextSecond(value: Any?): String {
    val raw = ssAsString(value)
    val parts = raw.split(':')
    var total = 0
    if (parts.size == 2) {
        val m = parts[0].toIntOrNull() ?: 0
        val s = parts[1].toIntOrNull() ?: 0
        total = m * 60 + s
    }
    total = minOf(total + 1, 99 * 60 + 59)
    return "${total / 60}:${(total % 60).toString().padStart(2, '0')}"
}

fun ssConcat(lhs: Any?, rhs: Any?): String = ssAsString(lhs) + ssAsString(rhs)

fun ssAsLowercase(value: Any?): String = ssAsString(value).lowercase()

/** MAUI NumericValidationBehavior / Double.TryParse. nil when the text is not a number. */
fun ssTryParseFloat(value: Any?): Double? =
    ssAsString(value).trim().toDoubleOrNull()

/** MAUI StringFormat '{0:F1}'. */
fun ssAsFixed1(value: Any?): String =
    String.format(java.util.Locale.US, "%.1f", ssDouble(value))

/** MAUI StringFormat '{0:F2}'. */
fun ssAsFixed2(value: Any?): String =
    String.format(java.util.Locale.US, "%.2f", ssDouble(value))

/** MAUI StringFormat '{0:P0}' (e.g. 0.5 → "50%"). */
fun ssAsPercent0(value: Any?): String {
    val pct = kotlin.math.round(ssDouble(value) * 100.0).toInt()
    return "$pct%"
}

/** ControlGallery NamedColor — FlyoutPageDemo seed. */
fun ssMauiNamedColors(): List<Any?> {
    fun color(name: String, hex: String, r: Double, g: Double, b: Double, h: Double, s: Double, l: Double): Any? =
        ssDict(listOf(
            Named("name") to name,
            Named("hex") to hex,
            Named("color") to hex,
            Named("red") to r,
            Named("green") to g,
            Named("blue") to b,
            Named("hue") to h,
            Named("saturation") to s,
            Named("luminosity") to l,
        ))
    return listOf(
        color("Aqua", "#00FFFF", 0.0, 1.0, 1.0, 0.5, 1.0, 0.5),
        color("Black", "#000000", 0.0, 0.0, 0.0, 0.0, 0.0, 0.0),
        color("Blue", "#0000FF", 0.0, 0.0, 1.0, 2.0 / 3.0, 1.0, 0.5),
        color("Fuchsia", "#FF00FF", 1.0, 0.0, 1.0, 5.0 / 6.0, 1.0, 0.5),
        color("Gray", "#808080", 0.5, 0.5, 0.5, 0.0, 0.0, 0.5),
        color("Green", "#008000", 0.0, 0.5, 0.0, 1.0 / 3.0, 1.0, 0.25),
        color("Lime", "#00FF00", 0.0, 1.0, 0.0, 1.0 / 3.0, 1.0, 0.5),
        color("Maroon", "#800000", 0.5, 0.0, 0.0, 0.0, 1.0, 0.25),
        color("Navy", "#000080", 0.0, 0.0, 0.5, 2.0 / 3.0, 1.0, 0.25),
        color("Olive", "#808000", 0.5, 0.5, 0.0, 1.0 / 6.0, 1.0, 0.25),
        color("Purple", "#800080", 0.5, 0.0, 0.5, 5.0 / 6.0, 1.0, 0.25),
        color("Red", "#FF0000", 1.0, 0.0, 0.0, 0.0, 1.0, 0.5),
        color("Silver", "#C0C0C0", 0.75, 0.75, 0.75, 0.0, 0.0, 0.75),
        color("Teal", "#008080", 0.0, 0.5, 0.5, 0.5, 1.0, 0.25),
        color("White", "#FFFFFF", 1.0, 1.0, 1.0, 0.0, 0.0, 1.0),
        color("Yellow", "#FFFF00", 1.0, 1.0, 0.0, 1.0 / 6.0, 1.0, 0.5),
    )
}

/** ControlGallery TabbedPageDemo ItemsSource (Red/Green/Blue/Yellow). */
fun ssMauiTabbedNamedColors(): List<Any?> {
    fun color(name: String, hex: String, r: Double, g: Double, b: Double, h: Double, s: Double, l: Double): Any? =
        ssDict(listOf(
            Named("name") to name,
            Named("hex") to hex,
            Named("color") to hex,
            Named("red") to r,
            Named("green") to g,
            Named("blue") to b,
            Named("hue") to h,
            Named("saturation") to s,
            Named("luminosity") to l,
        ))
    return listOf(
        color("Red", "#FF0000", 1.0, 0.0, 0.0, 0.0, 1.0, 0.5),
        color("Green", "#008000", 0.0, 0.5, 0.0, 1.0 / 3.0, 1.0, 0.25),
        color("Blue", "#0000FF", 0.0, 0.0, 1.0, 2.0 / 3.0, 1.0, 0.5),
        color("Yellow", "#FFFF00", 1.0, 1.0, 0.0, 1.0 / 6.0, 1.0, 0.5),
    )
}

/** ControlGallery AnimalData.All — CarouselView / CollectionView seed. */
fun ssMauiAnimals(): List<Any?> = listOf(
    ssDict(listOf(Named("name") to "Monkey", Named("location") to "Africa, Asia & the Americas", Named("image") to "monkey.png", Named("details") to "There are more than 260 species of monkeys. Old World monkeys live in Africa and Asia, and New World monkeys from southern Mexico to South America.")),
    ssDict(listOf(Named("name") to "Gorilla", Named("location") to "Central Africa", Named("image") to "gorilla.png", Named("details") to "Gorillas are the largest living primates. They live in family groups led by a dominant adult male, known as a silverback.")),
    ssDict(listOf(Named("name") to "Orangutan", Named("location") to "Borneo & Sumatra", Named("image") to "orangutan.png", Named("details") to "Orangutans spend most of their lives in trees, more than any other great ape. Their name comes from Malay words meaning \"person of the forest\".")),
    ssDict(listOf(Named("name") to "Lion", Named("location") to "Africa & India", Named("image") to "lion.png", Named("details") to "Lions live in social groups called prides. A lion's roar can be heard up to 8 kilometers away.")),
    ssDict(listOf(Named("name") to "Tiger", Named("location") to "Asia", Named("image") to "tiger.png", Named("details") to "Tigers are the largest living cat species. Like fingerprints, no two tigers have the same pattern of stripes.")),
    ssDict(listOf(Named("name") to "Elephant", Named("location") to "Africa & Asia", Named("image") to "elephant.png", Named("details") to "Elephants are the largest living land animals. They use their trunks to breathe, smell, drink, and pick things up.")),
    ssDict(listOf(Named("name") to "Giraffe", Named("location") to "Africa", Named("image") to "giraffe.png", Named("details") to "Giraffes are the tallest living land animals. Despite their long necks, they have seven neck vertebrae, the same number as humans.")),
    ssDict(listOf(Named("name") to "Zebra", Named("location") to "Africa", Named("image") to "zebra.png", Named("details") to "Every zebra has its own pattern of black and white stripes. Zebras live in herds and often graze alongside wildebeest.")),
    ssDict(listOf(Named("name") to "Giant panda", Named("location") to "China", Named("image") to "panda.png", Named("details") to "Giant pandas eat almost nothing but bamboo, and can spend more than 12 hours a day eating it.")),
    ssDict(listOf(Named("name") to "Koala", Named("location") to "Australia", Named("image") to "koala.png", Named("details") to "Koalas feed almost entirely on eucalyptus leaves, and sleep for up to 20 hours a day.")),
    ssDict(listOf(Named("name") to "Polar bear", Named("location") to "The Arctic", Named("image") to "polar_bear.png", Named("details") to "Polar bears have black skin under their thick, translucent fur. They mainly hunt seals from the sea ice.")),
    ssDict(listOf(Named("name") to "Penguin", Named("location") to "Southern Hemisphere", Named("image") to "penguin.png", Named("details") to "Penguins can't fly, but their flippers make them excellent swimmers. Almost all species live in the Southern Hemisphere.")),
    ssDict(listOf(Named("name") to "Kangaroo", Named("location") to "Australia", Named("image") to "kangaroo.png", Named("details") to "Kangaroos are marsupials that carry their young, called joeys, in a pouch. They move by hopping on their powerful hind legs.")),
    ssDict(listOf(Named("name") to "Sloth", Named("location") to "Central & South America", Named("image") to "sloth.png", Named("details") to "Sloths spend most of their lives hanging upside down in trees. They move so slowly that algae can grow in their fur.")),
    ssDict(listOf(Named("name") to "Flamingo", Named("location") to "Africa, Asia, Europe & the Americas", Named("image") to "flamingo.png", Named("details") to "Flamingos get their pink color from pigments in the algae and shrimp they eat. They often rest standing on one leg.")),
    ssDict(listOf(Named("name") to "Red fox", Named("location") to "Northern Hemisphere & Australia", Named("image") to "fox.png", Named("details") to "The red fox has the widest range of any wild carnivore. It lives across Europe, Asia, North America, and North Africa, and was introduced to Australia."))
)

/** ControlGallery SearchBarDemoPage — curated MAUI property name search (Live parity). */
fun ssSearchMauiProperties(value: Any?): String {
    val q = ssAsString(value).trim()
    if (q.isEmpty()) return "No .NET MAUI properties with the name of  were found"
    val catalog = listOf(
        "VisualElement" to ("Margin" to "Thickness"),
        "View" to ("Margin" to "Thickness"),
        "BoxView" to ("Color" to "Color"),
        "CheckBox" to ("Color" to "Color"),
        "Spinner" to ("Color" to "Color"),
        "ActivityIndicator" to ("Color" to "Color"),
        "Label" to ("TextColor" to "Color"),
        "Button" to ("TextColor" to "Color"),
        "Entry" to ("TextColor" to "Color"),
        "Frame" to ("BorderColor" to "Color"),
        "ProgressBar" to ("ProgressColor" to "Color")
    )
    val hits = catalog.filter { it.second.first == q }
    if (hits.isEmpty()) return "No .NET MAUI properties with the name of $q were found"
    return buildString {
        append("The ")
        hits.forEachIndexed { i, hit ->
            append("${hit.first} type defines a property named $q of type ${hit.second.second}")
            if (i < hits.lastIndex) append("; and the ")
        }
        append('.')
    }
}

/** MAUI StringFormat='{0:C}' (en-US). */
fun ssAsCurrency(value: Any?): String =
    java.text.NumberFormat.getCurrencyInstance(java.util.Locale.US).format(ssDouble(value))

/** MAUI DoubleToIntConverter — (int)Math.Round(value * ratio). */
fun ssDoubleToIntRatio(value: Any?, ratio: Any?): Int =
    kotlin.math.round(ssDouble(value) * ssDouble(ratio)).toInt()

fun ssIncludesSubstring(haystack: Any?, needle: Any?): Boolean =
    ssAsString(haystack).contains(ssAsString(needle))

/** 1-based collection index, or 0 when missing (Live `indexOf:`). Not Java List.indexOf (-1). */
fun ssIndexOf(collection: Any?, needle: Any?): Int {
    val list = ssCoerceList(collection)
    val want = ssAsString(needle)
    for (i in list.indices) {
        val item = list[i]
        if (item == needle || ssAsString(item) == want) return i + 1
    }
    return 0
}

fun ssIndexOfSubstring(haystack: Any?, needle: Any?): Int {
    val at = ssAsString(haystack).indexOf(ssAsString(needle))
    return if (at < 0) 0 else at + 1
}

fun ssTrim(value: Any?): String = ssAsString(value).trim()

fun ssJsonEscape(value: Any?): String {
    val sb = StringBuilder()
    for (c in ssAsString(value)) {
        when (c) {
            '\\' -> sb.append("\\\\")
            '"' -> sb.append("\\\"")
            '\n' -> sb.append("\\n")
            '\r' -> sb.append("\\r")
            '\t' -> sb.append("\\t")
            else -> sb.append(c)
        }
    }
    return sb.toString()
}

fun ssJsonField(json: Any?, field: Any?): String {
    val text = ssAsString(json)
    val marker = "\"${ssAsString(field)}\":\""
    val start = text.indexOf(marker)
    if (start < 0) return ""
    var i = start + marker.length
    val sb = StringBuilder()
    while (i < text.length) {
        val c = text[i++]
        if (c == '\\' && i < text.length) {
            when (val n = text[i++]) {
                'n' -> sb.append('\n')
                'r' -> sb.append('\r')
                't' -> sb.append('\t')
                '"' -> sb.append('"')
                '\\' -> sb.append('\\')
                else -> sb.append(n)
            }
            continue
        }
        if (c == '"') break
        sb.append(c)
    }
    return sb.toString()
}

fun ssLocalShortTime(value: Any?): String =
    java.time.LocalTime.now().format(java.time.format.DateTimeFormatter.ofLocalizedTime(java.time.format.FormatStyle.SHORT))

fun ssOsEnv(name: Any?): String = System.getenv(ssAsString(name)) ?: ""

fun ssMauiDefaultDevicePlatform(): String {
    val os = (System.getProperty("os.name") ?: "").lowercase()
    return when {
        os.contains("win") -> "WinUI"
        os.contains("mac") -> "MacCatalyst"
        else -> "Android"
    }
}

fun ssCopyFromTo(value: Any?, start: Any?, endInclusive: Any?): String {
    val text = ssAsString(value)
    var from = ssInt(start) - 1
    var to = ssInt(endInclusive)
    if (from < 0) from = 0
    if (to > text.length) to = text.length
    if (to <= from || from >= text.length) return ""
    return text.substring(from, to)
}

fun ssTodayDateString(value: Any?): String = java.time.LocalDate.now().toString()

fun ssHeadingDateString(value: Any?): String =
    java.time.LocalDate.now().format(java.time.format.DateTimeFormatter.ofPattern("EEEE, MMM d", java.util.Locale.US))

fun ssNowUniversalSortableString(value: Any?): String =
    java.time.ZonedDateTime.now(java.time.ZoneOffset.UTC)
        .format(java.time.format.DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss'Z'"))

fun ssAsUppercase(value: Any?): String = ssAsString(value).uppercase()

fun ssOr(lhs: Any?, rhs: Any?): Boolean = ssBool(lhs) || ssBool(ssCallBlock(rhs))

fun ssAnd(lhs: Any?, rhs: Any?): Boolean = ssBool(lhs) && ssBool(ssCallBlock(rhs))

fun ssInject(collection: Any?, initial: Any?, fn: Any?): Any? {
    var acc = initial
    for (item in ssCoerceList(collection))
        acc = ssCallBlock(fn, acc, item)
    return acc
}

/** MAUI GridItemsLayout Span — chunk a flat list into groups of N. */
fun ssInGroupsOf(collection: Any?, groupSize: Any?): List<Any?> {
    val n = maxOf(1, ssInt(groupSize))
    val list = ssCoerceList(collection)
    val groups = mutableListOf<Any?>()
    var i = 0
    while (i < list.size) {
        val group = mutableListOf<Any?>()
        var j = i
        while (j < list.size && j < i + n) {
            group.add(list[j])
            j++
        }
        groups.add(group)
        i += n
    }
    return groups
}

fun ssAdd(lhs: Any?, rhs: Any?): Any {
    if (lhs is Int && rhs is Int) return lhs + rhs
    return ssDouble(lhs) + ssDouble(rhs)
}

fun ssSub(lhs: Any?, rhs: Any?): Any {
    if (lhs is Int && rhs is Int) return lhs - rhs
    return ssDouble(lhs) - ssDouble(rhs)
}

fun ssMul(lhs: Any?, rhs: Any?): Any {
    if (lhs is Int && rhs is Int) return lhs * rhs
    return ssDouble(lhs) * ssDouble(rhs)
}

fun ssDiv(lhs: Any?, rhs: Any?): Any {
    val r = ssDouble(rhs)
    if (r == 0.0) return 0.0
    return ssDouble(lhs) / r
}

fun ssIntDiv(lhs: Any?, rhs: Any?): Any {
    val r = ssDouble(rhs)
    if (r == 0.0) return 0
    if (lhs is Int && rhs is Int) return lhs / rhs
    return kotlin.math.floor(ssDouble(lhs) / r).toInt()
}

fun ssMod(lhs: Any?, rhs: Any?): Any {
    val r = ssDouble(rhs)
    if (r == 0.0) return 0
    if (lhs is Int && rhs is Int) return lhs % rhs
    return ssDouble(lhs) % r
}

fun ssIfNil(value: Any?, nilBlock: Any?): Any? =
    if (value == null) ssCallBlock(nilBlock) else value

fun ssIfNotNil(value: Any?, notNilBlock: Any?): Any? =
    if (value == null) null else ssCallBlock(notNilBlock, value)

fun ssIfNilIfNotNil(value: Any?, nilBlock: Any?, notNilBlock: Any?): Any? =
    if (value == null) ssCallBlock(nilBlock) else ssCallBlock(notNilBlock, value)

fun ssEq(lhs: Any?, rhs: Any?): Boolean {
    if (lhs == null && rhs == null) return true
    if (lhs == null || rhs == null) return false
    if (lhs === rhs) return true
    if (lhs is Opt && rhs is Opt) {
        if (lhs.isSome != rhs.isSome) return false
        return !lhs.isSome || ssEq(lhs.value, rhs.value)
    }
    if (lhs is Res && rhs is Res) {
        if (lhs.isOk != rhs.isOk) return false
        return if (lhs.isOk) ssEq(lhs.value, rhs.value) else ssEq(lhs.error, rhs.error)
    }
    if (lhs is Named && rhs is Named) return lhs == rhs
    if (lhs is String && rhs is String) return lhs == rhs
    if (lhs is Int && rhs is Int) return lhs == rhs
    if (lhs is Double && rhs is Double) return lhs == rhs
    if (lhs is Number && rhs is Number) return lhs.toDouble() == rhs.toDouble()
    if (lhs is Boolean && rhs is Boolean) return lhs == rhs
    // Msg data objects / data classes (Standalone / Release)
    if (lhs == rhs) return true
    return ssAsString(lhs) == ssAsString(rhs)
}

fun ssLt(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) < ssDouble(rhs)
fun ssGt(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) > ssDouble(rhs)
fun ssLe(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) <= ssDouble(rhs)
fun ssGe(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) >= ssDouble(rhs)

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?): Any? = when (block) {
    is Opt -> if (block.isSome) block.value else null
    is Res -> if (block.isOk) block.value else null
    is Function0<*> -> block.invoke()
    is Function1<*, *> -> (block as Function1<Any?, Any?>).invoke(null)
    else -> block
}

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?, arg: Any?): Any? = when (block) {
    is Function1<*, *> -> (block as Function1<Any?, Any?>).invoke(arg)
    is Function0<*> -> block.invoke()
    else -> block
}

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?, arg1: Any?, arg2: Any?): Any? = when (block) {
    is Function2<*, *, *> -> (block as Function2<Any?, Any?, Any?>).invoke(arg1, arg2)
    is Function1<*, *> -> (block as Function1<Any?, Any?>).invoke(arg1)
    is Function0<*> -> block.invoke()
    else -> block
}

fun ssMatch(subject: Any?, cases: List<Pair<Any?, Any?>>): Any? {
    if (subject is Opt) {
        val tag = if (subject.isSome) "some" else "none"
        for ((pattern, branch) in cases) {
            if (pattern is Named && pattern.name == tag) {
                return if (subject.isSome) ssCallBlock(branch, subject.value) else ssCallBlock(branch)
            }
        }
    } else if (subject is Res) {
        val tag = if (subject.isOk) "ok" else "error"
        for ((pattern, branch) in cases) {
            if (pattern is Named && pattern.name == tag) {
                return if (subject.isOk) ssCallBlock(branch, subject.value) else ssCallBlock(branch, subject.error)
            }
        }
    }
    var wildcard: Any? = null
    for ((pattern, branch) in cases) {
        if (pattern is Named && pattern.name == "_") {
            wildcard = branch
            continue
        }
        if (ssEq(subject, pattern)) {
            return ssCallBlock(branch, subject)
        }
    }
    return if (wildcard != null) ssCallBlock(wildcard, subject) else null
}

// =========================================================================
// =========================================================================

class Opt private constructor(val isSome: Boolean, val value: Any?) {
    companion object {
        val none: Opt = Opt(false, null)
        fun some(value: Any?): Opt = Opt(true, value)
        fun ofNullable(value: Any?): Opt = if (value == null) none else some(value)
    }
    override fun toString(): String = if (isSome) "Some(${ssAsString(value)})" else "None"
}

class Res private constructor(val isOk: Boolean, val value: Any?, val error: Any?) {
    companion object {
        fun ok(value: Any?): Res = Res(true, value, null)
        fun error(err: Any?): Res = Res(false, null, err)
    }
    override fun toString(): String = if (isOk) "Ok(${ssAsString(value)})" else "Error(${ssAsString(error)})"
}

open class ComputationBuilder : AppObject() {
    open fun bindDo(m: Any?, fn: Any?): Any? = ssCallBlock(fn, m)
    open fun `return`(value: Any?): Any? = value
    open fun returnFrom(m: Any?): Any? = m
    open fun zero(): Any? = null
    open fun yield(value: Any?): Any? = `return`(value)
    open fun yieldFrom(m: Any?): Any? = returnFrom(m)
    open fun combineWith(first: Any?, secondBlock: Any?): Any? =
        bindDo(first, { _: Any? -> ssCallBlock(secondBlock) })
    open fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var acc: Any? = zero()
        for (item in ssCoerceList(collection)) {
            acc = combineWith(acc, { ssCallBlock(bodyBlock, item) })
        }
        return acc
    }
    open fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? =
        bindDo(first, { a: Any? -> bindDo(second, { b: Any? -> ssCallBlock(fn, a, b) }) })
}

open class OptionBuilder : ComputationBuilder() {
    companion object { val shared = OptionBuilder() }
    override fun bindDo(m: Any?, fn: Any?): Any? {
        val opt = ssCoerceOption(m)
        return if (opt.isSome) ssCallBlock(fn, opt.value) else Opt.none
    }
    override fun `return`(value: Any?): Any? = Opt.some(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceOption(m)
    override fun zero(): Any? = Opt.none
    override fun combineWith(first: Any?, secondBlock: Any?): Any? {
        val opt = ssCoerceOption(first)
        return if (opt.isSome) opt else ssCallBlock(secondBlock)
    }
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val o1 = ssCoerceOption(first)
        val o2 = ssCoerceOption(second)
        return if (o1.isSome && o2.isSome) ssCallBlock(fn, o1.value, o2.value) else Opt.none
    }
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var last: Any? = Opt.some(null)
        for (item in ssCoerceList(collection)) {
            val step = ssCallBlock(bodyBlock, item)
            if (step is Opt && !step.isSome) return Opt.none
            last = step
        }
        return last
    }
}

open class ResultBuilder : ComputationBuilder() {
    companion object { val shared = ResultBuilder() }
    override fun bindDo(m: Any?, fn: Any?): Any? {
        val res = ssCoerceResult(m)
        return if (res.isOk) ssCallBlock(fn, res.value) else res
    }
    override fun `return`(value: Any?): Any? = Res.ok(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceResult(m)
    override fun zero(): Any? = Res.ok(null)
    override fun combineWith(first: Any?, secondBlock: Any?): Any? {
        if (first is Res && !first.isOk) return first
        return ssCallBlock(secondBlock)
    }
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val r1 = ssCoerceResult(first)
        val r2 = ssCoerceResult(second)
        if (!r1.isOk) return r1
        if (!r2.isOk) return r2
        return ssCallBlock(fn, r1.value, r2.value)
    }
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var last: Any? = Res.ok(null)
        for (item in ssCoerceList(collection)) {
            val step = ssCallBlock(bodyBlock, item)
            if (step is Res && !step.isOk) return step
            last = step
        }
        return last
    }
}

open class ListBuilder : ComputationBuilder() {
    companion object { val shared = ListBuilder() }
    override fun bindDo(m: Any?, fn: Any?): Any? = ssFlatMap(m, fn)
    override fun `return`(value: Any?): Any? = listOf<Any?>(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceList(m)
    override fun zero(): Any? = emptyList<Any?>()
    override fun yield(value: Any?): Any? = listOf<Any?>(value)
    override fun yieldFrom(m: Any?): Any? = ssCoerceList(m)
    override fun combineWith(first: Any?, secondBlock: Any?): Any? = ssListConcat(first, ssCallBlock(secondBlock))
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? = ssFlatMap(collection, bodyBlock)
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val acc = mutableListOf<Any?>()
        val list2 = ssCoerceList(second)
        for (a in ssCoerceList(first)) {
            for (b in list2) {
                val mapped = ssCallBlock(fn, a, b)
                if (mapped is List<*>) acc.addAll(mapped)
                else if (mapped != null) acc.add(mapped)
            }
        }
        return acc
    }
}

fun ssCoerceOption(value: Any?): Opt = when (value) {
    is Opt -> value
    null -> Opt.none
    else -> Opt.some(value)
}

fun ssCoerceResult(value: Any?): Res = when (value) {
    is Res -> value
    else -> Res.ok(value)
}

fun ssCoerceList(value: Any?): List<Any?> = when (value) {
    is List<*> -> value.toList()
    null -> emptyList()
    else -> listOf(value)
}

fun ssMonadBind(builder: Any?, m: Any?, fn: Any?): Any? =
    if (builder is ComputationBuilder) builder.bindDo(m, fn) else ssCallBlock(fn, m)

fun ssMonadReturn(builder: Any?, value: Any?): Any? =
    if (builder is ComputationBuilder) builder.`return`(value) else value

fun ssMonadReturnFrom(builder: Any?, m: Any?): Any? =
    if (builder is ComputationBuilder) builder.returnFrom(m) else m

fun ssMonadZero(builder: Any?): Any? =
    if (builder is ComputationBuilder) builder.zero() else null

fun ssMonadYield(builder: Any?, value: Any?): Any? =
    if (builder is ComputationBuilder) builder.yield(value) else value

fun ssMonadYieldFrom(builder: Any?, m: Any?): Any? =
    if (builder is ComputationBuilder) builder.yieldFrom(m) else m

fun ssMonadCombine(builder: Any?, first: Any?, secondBlock: Any?): Any? =
    if (builder is ComputationBuilder) builder.combineWith(first, secondBlock) else ssCallBlock(secondBlock)

fun ssMonadFor(builder: Any?, collection: Any?, bodyBlock: Any?): Any? =
    if (builder is ComputationBuilder) builder.forDo(collection, bodyBlock) else null

fun ssMonadMerge(builder: Any?, first: Any?, second: Any?, fn: Any?): Any? =
    if (builder is ComputationBuilder) builder.mergeWithDo(first, second, fn) else ssCallBlock(fn, first, second)

fun ssIsSome(x: Any?): Boolean = (x as? Opt)?.isSome ?: false
fun ssIsNone(x: Any?): Boolean = (x as? Opt)?.let { !it.isSome } ?: (x == null)
fun ssIsOk(x: Any?): Boolean = (x as? Res)?.isOk ?: false
fun ssIsError(x: Any?): Boolean = (x as? Res)?.let { !it.isOk } ?: false
fun ssErrorValue(x: Any?): Any? = (x as? Res)?.error

fun ssDefaultValue(x: Any?, fallback: Any?): Any? = when (x) {
    is Opt -> if (x.isSome) x.value else fallback
    is Res -> if (x.isOk) x.value else fallback
    else -> x ?: fallback
}

fun ssDefaultWith(x: Any?, fn: Any?): Any? = when (x) {
    is Opt -> if (x.isSome) x.value else ssCallBlock(fn)
    is Res -> if (x.isOk) x.value else ssCallBlock(fn, x.error)
    else -> x ?: ssCallBlock(fn)
}

fun ssMap(x: Any?, fn: Any?): Any? = when (x) {
    is Opt -> if (x.isSome) Opt.some(ssCallBlock(fn, x.value)) else Opt.none
    is Res -> if (x.isOk) Res.ok(ssCallBlock(fn, x.value)) else x
    is List<*> -> x.map { ssCallBlock(fn, it) }
    else -> x
}

fun ssMapError(x: Any?, fn: Any?): Any? =
    if (x is Res && !x.isOk) Res.error(ssCallBlock(fn, x.error)) else x

fun ssBind(x: Any?, fn: Any?): Any? = when (x) {
    is Opt -> if (x.isSome) ssCoerceOption(ssCallBlock(fn, x.value)) else Opt.none
    is Res -> if (x.isOk) ssCoerceResult(ssCallBlock(fn, x.value)) else x
    is List<*> -> ssFlatMap(x, fn)
    else -> x
}

fun ssFilter(x: Any?, fn: Any?): Any? = when (x) {
    is Opt -> if (x.isSome && ssBool(ssCallBlock(fn, x.value))) x else Opt.none
    is List<*> -> x.filter { ssBool(ssCallBlock(fn, it)) }
    else -> x
}

fun ssMatchSomeNone(x: Any?, someFn: Any?, noneFn: Any?): Any? {
    val o = ssCoerceOption(x)
    return if (o.isSome) ssCallBlock(someFn, o.value) else ssCallBlock(noneFn)
}

fun ssMatchOkError(x: Any?, okFn: Any?, errFn: Any?): Any? {
    val r = ssCoerceResult(x)
    return if (r.isOk) ssCallBlock(okFn, r.value) else ssCallBlock(errFn, r.error)
}

fun ssCollect(x: Any?, fn: Any?): List<Any?> = ssCoerceList(x).map { ssCallBlock(fn, it) }
fun ssSelect(x: Any?, fn: Any?): List<Any?> = ssCoerceList(x).filter { ssBool(ssCallBlock(fn, it)) }

fun ssFlatMap(x: Any?, fn: Any?): List<Any?> {
    val acc = mutableListOf<Any?>()
    for (item in ssCoerceList(x)) {
        val mapped = ssCallBlock(fn, item)
        if (mapped is List<*>) acc.addAll(mapped)
        else if (mapped != null) acc.add(mapped)
    }
    return acc
}

fun ssListConcat(first: Any?, second: Any?): List<Any?> {
    val acc = ssCoerceList(first).toMutableList()
    if (second is List<*>) acc.addAll(second)
    else if (second != null) acc.add(second)
    return acc
}

object NativeAotBridge {
    fun calculateTax(amount: Any?, taxRate: Any?): Double {
        val raw = ssDouble(amount) * (1.0 + ssDouble(taxRate))
        return kotlin.math.round(raw * 100.0) / 100.0
    }
}

object AndroidKeystoreVault {
    fun sealSecret(plainText: Any?, keySeed: Any?): String {
        return "sealed:${ssAsString(plainText)}:${ssAsString(keySeed)}"
    }
}


// =========================================================================
// Canonical AppIr Primitive Schema Types & Bindings
// =========================================================================

enum class AppIrErrorKind {
    NONE,
    INVALID_ARGUMENT,
    NOT_FOUND,
    PERMISSION_DENIED,
    CANCELLED,
    TIMEOUT,
    NETWORK_ERROR,
    HTTP_STATUS_ERROR,
    IO_ERROR,
    CRYPTO_ERROR,
    FORMAT_ERROR,
    UNSUPPORTED_OPERATION
}

data class AppIrError(
    val kind: AppIrErrorKind,
    val detail: String? = null
)

sealed class AppIrResult<out T> {
    data class Ok<out T>(val value: T) : AppIrResult<T>()
    data class Err(val error: AppIrError) : AppIrResult<Nothing>()

    fun toRuntimeResult(): Res = when (this) {
        is Ok -> Res.ok(value)
        is Err -> Res.error(error.detail ?: error.kind.name)
    }
}

object AppPrimitives {
    fun pricingCalculateTax(amount: Double, taxRate: Double): AppIrResult<Double> {
        if (!amount.isFinite() || !taxRate.isFinite()) {
            return AppIrResult.Err(AppIrError(AppIrErrorKind.INVALID_ARGUMENT, "Amount and taxRate must be finite."))
        }
        val rounded = kotlin.math.round(amount * (1.0 + taxRate) * 100.0) / 100.0
        return AppIrResult.Ok(rounded)
    }

    fun osEnv(name: String): AppIrResult<String?> {
        if (name.isBlank()) {
            return AppIrResult.Err(AppIrError(AppIrErrorKind.INVALID_ARGUMENT, "Variable name is required."))
        }
        val value: String? = System.getenv(name)
        return AppIrResult.Ok(value)
    }

    fun syncEnqueueRecord(entityId: String, payloadJson: String): AppIrResult<String> {
        if (entityId.isBlank()) {
            return AppIrResult.Err(AppIrError(AppIrErrorKind.INVALID_ARGUMENT, "EntityId is required."))
        }
        return AppIrResult.Ok("QUEUED[$entityId] -> local ($payloadJson)")
    }

    fun transcriptShow(message: String): AppIrResult<Unit> {
        println(message)
        return AppIrResult.Ok(Unit)
    }

    fun screenWidth(): AppIrResult<Long> = AppIrResult.Ok(1024L)
    fun screenHeight(): AppIrResult<Long> = AppIrResult.Ok(768L)
    fun speechLocales(): AppIrResult<List<String>> =
        AppIrResult.Ok(listOf("en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN"))

    fun <T> toRuntimeOption(value: T?): Opt =
        if (value == null) Opt.none else Opt.some(value)
    val registeredContracts: List<String> = listOf(
        "io.talkdsl.http.Get",
        "io.talkdsl.http.GetBytes",
        "io.talkdsl.http.Post",
        "io.talkdsl.os.Env",
        "io.talkdsl.io.TranscriptShow",
        "io.talkdsl.io.TranscriptShowCr",
        "io.talkdsl.io.TranscriptCr",
        "io.talkdsl.io.TranscriptClear",
        "io.talkdsl.random.RgbHex",
        "io.talkdsl.random.RandomRgbHex",
        "io.talkdsl.storage.PickFolder",
        "io.talkdsl.storage.PickFolderInitial",
        "io.talkdsl.storage.CountFiles",
        "io.talkdsl.speech.Listen",
        "io.talkdsl.speech.Stop",
        "io.talkdsl.speech.Locales",
        "io.talkdsl.speech.Speak",
        "io.talkdsl.speech.SpeakLocale",
        "io.talkdsl.ui.ScreenWidth",
        "io.talkdsl.ui.ScreenHeight",
        "io.talkdsl.ui.ScreenOrientation",
        "io.talkdsl.ui.ScreenSizeClass",
        "io.talkdsl.pricing.CalculateTax",
        "io.talkdsl.crypto.SealSecret",
        "io.talkdsl.sync.EnqueueRecord",
    )
}
sealed class Msg {
    data object AddSample : Msg()
    data object CancelAll : Msg()
    data object CancelJob : Msg()
    data object ClearBanner : Msg()
    data object CloseMenu : Msg()
    data object Decrement : Msg()
    data object Error : Msg()
    data object FetchHttp : Msg()
    data class HttpFailed(val error: Any? = null, val payload: Any? = null) : Msg()
    data class HttpLoaded(val error: Any? = null, val payload: Any? = null) : Msg()
    data object Increment : Msg()
    data class JobDone(val error: Any? = null, val value: Any? = null) : Msg()
    data class JobFailed(val error: Any? = null, val value: Any? = null) : Msg()
    data object Payload : Msg()
    data object RemoveLast : Msg()
    data object RunJob : Msg()
    data object ShowHome : Msg()
    data object ShowSettings : Msg()
    data object StartTimer : Msg()
    data object Tick : Msg()
    data object TimerDone : Msg()
    data object Toggle : Msg()
    data object ToggleMenu : Msg()
    data object Type : Msg()
    data object Value : Msg()
}

/** Payload / type access for Standalone Msg (replaces `msg at: #field`). */
fun ssMsgAt(msg: Any?, key: Any?): Any? {
    val k = ssKeyString(key)
    if (k == "type") return msg
    return when (msg) {
        is Msg.HttpFailed -> when (k) {
            "error" -> msg.error
            "payload" -> msg.payload
            else -> null
        }
        is Msg.HttpLoaded -> when (k) {
            "error" -> msg.error
            "payload" -> msg.payload
            else -> null
        }
        is Msg.JobDone -> when (k) {
            "error" -> msg.error
            "value" -> msg.value
            else -> null
        }
        is Msg.JobFailed -> when (k) {
            "error" -> msg.error
            "value" -> msg.value
            else -> null
        }
        else -> null
    }
}

data class AsyncDemoAppModel(
    val status: Any? = "Idle",
    val ticks: Any? = 0,
    val response: Any? = "Click Start Timer or Fetch HTTP"
)

data class AsyncTimerAppModel(
    val running: Any? = false,
    val seconds: Any? = 0,
    val banner: Any? = "Ready",
    val result: Any? = "None"
)

data class CounterAppModel(
    val count: Any? = 0,
    val step: Any? = 1
)

data class FlyoutMenuAppModel(
    val menuOpen: Any? = false,
    val page: Any? = "Home"
)

data class TodoAppModel(
    val items: Any? = emptyList<Any?>()
)

open class CounterApp : MvuApp() {

    override fun init(): Any? = CounterAppModel(count = 0, step = 1)

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var count: Any? = null
        var step: Any? = null
        count = (model as CounterAppModel).count
        step = (model as CounterAppModel).step
        if (msg == Msg.Increment) {
            return (model as CounterAppModel).copy(count = ssAdd(count, step))
        }
        if (msg == Msg.Decrement) {
            return (model as CounterAppModel).copy(count = ssSub(count, step))
        }
        return model
    }

    override fun usesComposeView(): Boolean = true

    @Composable
    override fun ComposeView(model: Any?, dispatch: Any?) {
        val m = model as? CounterAppModel ?: return
        val d: (Msg) -> Unit = { msg -> ssCallBlock(dispatch, msg); Unit }
        Column(modifier = Modifier.padding(24.dp).clickable(onClick = { d(Msg.Decrement) }), verticalArrangement = Arrangement.spacedBy(16.dp)) {
            Text(text = "Count: " + m.count.toString(), fontSize = 28.sp, fontWeight = FontWeight.Bold)
            Row(modifier = Modifier, horizontalArrangement = Arrangement.spacedBy(20.dp)) {
                Button(onClick = { d(Msg.Decrement) }) { Text("-") }
                Button(onClick = { d(Msg.Increment) }) { Text("+") }
            }
        }
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? = Widget("VerticalStack")
}

open class TodoApp : MvuApp() {

    override fun init(): Any? = TodoAppModel(items = emptyList<Any?>())

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var items: Any? = null
        items = (model as TodoAppModel).items
        return ssMatch(msg, listOf(Msg.AddSample to { (model as TodoAppModel).copy(items = ssAddImmutable(items, "New Task Item")) }, Msg.RemoveLast to { (model as TodoAppModel).copy(items = ssRemoveAtImmutable(items, ssSize(items))) }, Named("_") to { model }))
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = Widget("VerticalStack"); ssWidgetProp(_r1, "spacing", 14); ssWidgetProp(_r1, "padding", 20); ssWidgetAdd(_r1, run { val _r2: Any? = Widget("Label"); ssWidgetProp(_r2, "text", "TalkDSL Todo List"); ssWidgetProp(_r2, "fontSize", 24); ssWidgetFlag(_r2, "bold") }); ssWidgetAdd(_r1, run { val _r3: Any? = Widget("HorizontalStack"); ssWidgetProp(_r3, "spacing", 10); ssWidgetAdd(_r3, run { val _r4: Any? = Widget("Button"); ssWidgetProp(_r4, "text", "+ Add Task"); ssWidgetProp(_r4, "onTap", { ssCallBlock(dispatch, Msg.AddSample) }) }); ssWidgetAdd(_r3, run { val _r5: Any? = Widget("Button"); ssWidgetProp(_r5, "text", "Remove Last"); ssWidgetProp(_r5, "onTap", { ssCallBlock(dispatch, Msg.RemoveLast) }) }); _r3 }); ssWidgetAdd(_r1, run { val _r6: Any? = Widget("ListView"); ssWidgetProp(_r6, "items", (model as TodoAppModel).items); ssWidgetProp(_r6, "spacing", 8) }); _r1 }
    }
}

open class CheckoutService : AppObject() {
    var lastTotal: Any? = null
    var lastSyncReceipt: Any? = null

    open fun syncOrderAndroid(uid: Any?): Any? {
        var engine: Any? = null
        engine = OfflineSyncEngine("https://api.example.com")
        return (engine as OfflineSyncEngine).enqueueRecord(ssAsString(uid), ssAsString("{\"platform\":\"android\"}"))
    }

    open fun processOrderAmountTaxRateUserId(amount: Any?, rate: Any?, uid: Any?): Any? {
        var total: Any? = null
        var syncEngine: Any? = null
        total = NativeAotBridge.calculateTax(amount, rate)
        this.lastTotal = total
        syncEngine = OfflineSyncEngine("https://api.example.com")
        this.lastSyncReceipt = (syncEngine as OfflineSyncEngine).enqueueRecord(ssAsString(uid), ssAsString("{\"status\":\"paid\"}"))
        return this.lastSyncReceipt
    }
}

open class MyCounterApp : CounterApp() {

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = ssSend(super, "viewDispatch", model, dispatch); ssWidgetProp(_r1, "backgroundColor", Named("blue")); _r1 }
    }
}

open class AsyncDemoApp : MvuApp() {

    override fun init(): Any? = AsyncDemoAppModel(status = "Idle", ticks = 0, response = "Click Start Timer or Fetch HTTP")

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var rawType: Any? = null
        var msgType: Any? = null
        rawType = ssMsgAt(msg, Named("type"))
        msgType = (if (ssBool(ssEq(rawType, null))) ssCallBlock({ msg }) else ssCallBlock({ rawType }))
        return ssMatch(msgType, listOf(Msg.StartTimer to { ssWithCmd((model as AsyncDemoAppModel).copy(status = "Timer running (800ms)..."), AppCmd.delay(800, Msg.TimerDone, Named("timer"))) }, Msg.TimerDone to { (model as AsyncDemoAppModel).copy(status = "Timer completed").copy(ticks = ssAdd((model as AsyncDemoAppModel).ticks, 1)) }, Msg.FetchHttp to { ssWithCmd((model as AsyncDemoAppModel).copy(status = "Fetching https://httpbin.org/uuid ..."), ssTaskToCmd(HttpBridge.get("https://httpbin.org/uuid"), Msg.FetchHttp, { body: Any? -> Msg.HttpLoaded(payload = body) }, { err: Any? -> Msg.HttpFailed(error = err) })) }, Msg.HttpLoaded to { (model as AsyncDemoAppModel).copy(status = "HTTP Loaded").copy(response = ssMsgAt(msg, Named("payload"))) }, Msg.HttpFailed to { (model as AsyncDemoAppModel).copy(status = "HTTP Error").copy(response = ssMsgAt(msg, Named("error"))) }, Msg.CancelAll to { ssWithCmd((model as AsyncDemoAppModel).copy(status = "Cancelled in-flight commands"), AppCmd.batch(listOf<Any?>(AppCmd.cancel(Named("timer")), AppCmd.cancel(Msg.FetchHttp)))) }, Named("_") to { model }))
    }

    override fun usesComposeView(): Boolean = true

    @Composable
    override fun ComposeView(model: Any?, dispatch: Any?) {
        val m = model as? AsyncDemoAppModel ?: return
        val d: (Msg) -> Unit = { msg -> ssCallBlock(dispatch, msg); Unit }
        Column(modifier = Modifier.padding(20.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            Text(text = "TalkDSL Async MVU Demo", fontSize = 24.sp, fontWeight = FontWeight.Bold)
            Text(text = "Status: " + m.status.toString(), fontSize = 16.sp)
            Text(text = "Completed Timers: " + m.ticks.toString(), fontSize = 16.sp)
            Text(text = "Response: " + m.response.toString(), fontSize = 14.sp)
            Row(modifier = Modifier, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Button(onClick = { d(Msg.StartTimer) }) { Text("Start Timer (800ms)") }
                Button(onClick = { d(Msg.FetchHttp) }) { Text("Fetch HTTP") }
                Button(onClick = { d(Msg.CancelAll) }) { Text("Cancel Active") }
            }
        }
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? = Widget("VerticalStack")
}

open class AsyncTimerApp : MvuApp() {

    override fun init(): Any? = AsyncTimerAppModel(running = false, seconds = 0, banner = "Ready", result = "None")

    override fun subscriptions(model: Any?): Any? {
        if (ssBool((model as AsyncTimerAppModel).running)) {
            return AppSub.every(Named("clock"), 1000, Msg.Tick)
        }
        return AppSub.None
    }

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var rawType: Any? = null
        var msgType: Any? = null
        rawType = ssMsgAt(msg, Named("type"))
        msgType = (if (ssBool(ssEq(rawType, null))) ssCallBlock({ msg }) else ssCallBlock({ rawType }))
        return ssMatch(msgType, listOf(Msg.Toggle to { var nextRunning: Any? = null; nextRunning = (if (ssBool((model as AsyncTimerAppModel).running)) ssCallBlock({ false }) else ssCallBlock({ true })); (model as AsyncTimerAppModel).copy(running = nextRunning).copy(banner = (if (ssBool(nextRunning)) ssCallBlock({ "Timer running" }) else ssCallBlock({ "Timer paused" }))) }, Msg.Tick to { (model as AsyncTimerAppModel).copy(seconds = ssAdd((model as AsyncTimerAppModel).seconds, 1)) }, Msg.RunJob to { ssWithCmd((model as AsyncTimerAppModel).copy(banner = "Computing in background..."), AppCmd.run({ ssMul(ssAdd(100, 25), 4) }, { `val`: Any? -> Msg.JobDone(value = `val`) }, { err: Any? -> Msg.JobFailed(error = err) }, Named("compute"))) }, Msg.JobDone to { ssWithCmd((model as AsyncTimerAppModel).copy(result = ssAsString(ssMsgAt(msg, Named("value")))).copy(banner = "Background job finished"), AppCmd.delay(1200, Msg.ClearBanner)) }, Msg.JobFailed to { (model as AsyncTimerAppModel).copy(result = ssAsString(ssMsgAt(msg, Named("error")))).copy(banner = "Background job failed") }, Msg.CancelJob to { ssWithCmd((model as AsyncTimerAppModel).copy(banner = "Cancelled background job"), AppCmd.batch(listOf<Any?>(AppCmd.cancel(Named("compute")), AppCmd.delay(600, Msg.ClearBanner)))) }, Msg.ClearBanner to { (model as AsyncTimerAppModel).copy(banner = "Ready") }, Named("_") to { model }))
    }

    override fun usesComposeView(): Boolean = true

    @Composable
    override fun ComposeView(model: Any?, dispatch: Any?) {
        val m = model as? AsyncTimerAppModel ?: return
        val d: (Msg) -> Unit = { msg -> ssCallBlock(dispatch, msg); Unit }
        Column(modifier = Modifier.padding(20.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
            Text(text = "TalkDSL Multitasking (Cmd + Sub)", fontSize = 22.sp, fontWeight = FontWeight.Bold)
            Text(text = "Elapsed Seconds: " + m.seconds.toString(), fontSize = 18.sp)
            Text(text = "Banner: " + m.banner.toString(), fontSize = 15.sp)
            Text(text = "Last Job Result: " + m.result.toString(), fontSize = 15.sp)
            Row(modifier = Modifier, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Button(onClick = { d(Msg.Toggle) }) { Text("Start / Pause Timer") }
                Button(onClick = { d(Msg.RunJob) }) { Text("Run Background Job") }
                Button(onClick = { d(Msg.CancelJob) }) { Text("Cancel Job") }
            }
        }
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? = Widget("VerticalStack")
}

open class FlyoutMenuApp : MvuApp() {

    override fun init(): Any? = FlyoutMenuAppModel(menuOpen = false, page = "Home")

    override fun updateModel(msg: Any?, model: Any?): Any? {
        return ssMatch(msg, listOf(Msg.ToggleMenu to { (model as FlyoutMenuAppModel).copy(menuOpen = (if (ssBool((model as FlyoutMenuAppModel).menuOpen)) ssCallBlock({ false }) else ssCallBlock({ true }))) }, Msg.CloseMenu to { (model as FlyoutMenuAppModel).copy(menuOpen = false) }, Msg.ShowHome to { (model as FlyoutMenuAppModel).copy(page = "Home").copy(menuOpen = false) }, Msg.ShowSettings to { (model as FlyoutMenuAppModel).copy(page = "Settings").copy(menuOpen = false) }, Named("_") to { model }))
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = Widget("Flyout"); ssWidgetProp(_r1, "isOpen", (model as FlyoutMenuAppModel).menuOpen); ssWidgetProp(_r1, "paneWidth", 250); ssWidgetProp(_r1, "onDismiss", { ssCallBlock(dispatch, Msg.CloseMenu) }); ssWidgetSetChild(_r1, 0, run { val _r2: Any? = Widget("VerticalStack"); ssWidgetProp(_r2, "spacing", 12); ssWidgetProp(_r2, "padding", 16); ssWidgetProp(_r2, "backgroundColor", "#1E1E2E"); ssWidgetAdd(_r2, run { val _r3: Any? = Widget("Label"); ssWidgetProp(_r3, "text", "Menu"); ssWidgetProp(_r3, "fontSize", 20); ssWidgetFlag(_r3, "bold"); _r3 }); ssWidgetAdd(_r2, run { val _r4: Any? = Widget("Button"); ssWidgetProp(_r4, "text", "Home"); ssWidgetProp(_r4, "onTap", { ssCallBlock(dispatch, Msg.ShowHome) }); _r4 }); ssWidgetAdd(_r2, run { val _r5: Any? = Widget("Button"); ssWidgetProp(_r5, "text", "Settings"); ssWidgetProp(_r5, "onTap", { ssCallBlock(dispatch, Msg.ShowSettings) }); _r5 }); _r2 }); ssWidgetSetChild(_r1, 1, run { val _r6: Any? = Widget("VerticalStack"); ssWidgetProp(_r6, "spacing", 14); ssWidgetProp(_r6, "padding", 20); ssWidgetAdd(_r6, run { val _r7: Any? = Widget("Button"); ssWidgetProp(_r7, "text", "Open menu"); ssWidgetProp(_r7, "onTap", { ssCallBlock(dispatch, Msg.ToggleMenu) }); _r7 }); ssWidgetAdd(_r6, run { val _r8: Any? = Widget("Label"); ssWidgetProp(_r8, "text", ssConcat("Page: ", ssAsString((model as FlyoutMenuAppModel).page))); ssWidgetProp(_r8, "fontSize", 22); ssWidgetFlag(_r8, "bold"); _r8 }); _r6 }); _r1 }
    }
}

