package com.smallsharp.generated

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

import com.smallsharp.sync.OfflineSyncEngine

// =========================================================================
// SmallSharp Kotlin Runtime
// =========================================================================

data class SmallSharpSymbol(val name: String) {
    override fun toString(): String = "#$name"
}

open class SmallSharpObject {
    open fun yourself(): Any? = this
}

open class SmallSharpMVUApp : SmallSharpObject() {
    open fun init(): Any? = ssDict(emptyList())
    open fun updateModel(msg: Any?, model: Any?): Any? = model
    open fun viewDispatch(model: Any?, dispatch: Any?): Any? = SmallSharpWidget("VerticalStack")
    open fun subscriptions(model: Any?): Any? = SmallSharpSub.None
}

class SmallSharpWidget(val kind: String) {
    val props: MutableMap<String, Any?> = linkedMapOf()
    val children: MutableList<SmallSharpWidget> = mutableListOf()

    fun prop(key: String): Any? = props[key]
    fun stringProp(key: String, default: String = ""): String =
        props[key]?.let { ssAsString(it) } ?: default
    fun doubleProp(key: String, default: Double = 0.0): Double =
        props[key]?.let { ssDouble(it) } ?: default
    fun boolProp(key: String): Boolean = ssBool(props[key])
    fun colorProp(key: String): SmallSharpColor? = ssColor(props[key])

    override fun toString(): String = "a $kind(children: ${children.size})"
}

data class SmallSharpColor(val argb: Long)

fun ssColor(value: Any?): SmallSharpColor? {
    if (value == null) return null
    val raw = ((value as? SmallSharpSymbol)?.name ?: ssAsString(value)).trim()
    return when (raw.lowercase()) {
        "blue" -> SmallSharpColor(0xFF007AFF)
        "red" -> SmallSharpColor(0xFFFF3B30)
        "green" -> SmallSharpColor(0xFF34C759)
        "yellow" -> SmallSharpColor(0xFFFFCC00)
        "orange" -> SmallSharpColor(0xFFFF9500)
        "purple" -> SmallSharpColor(0xFFAF52DE)
        "pink" -> SmallSharpColor(0xFFFF2D55)
        "gray", "grey" -> SmallSharpColor(0xFF8E8E93)
        "white" -> SmallSharpColor(0xFFFFFFFF)
        "black" -> SmallSharpColor(0xFF000000)
        "clear", "transparent" -> SmallSharpColor(0x00000000)
        "cyan" -> SmallSharpColor(0xFF32ADE6)
        "teal" -> SmallSharpColor(0xFF30B0C7)
        "indigo" -> SmallSharpColor(0xFF5856D6)
        "mint" -> SmallSharpColor(0xFF00C7BE)
        "brown" -> SmallSharpColor(0xFFA2845E)
        else -> {
            val hex = if (raw.startsWith("#")) raw.drop(1) else raw
            when (hex.length) {
                6 -> hex.toLongOrNull(16)?.let { SmallSharpColor(0xFF000000L or it) }
                8 -> hex.toLongOrNull(16)?.let { SmallSharpColor(it) }
                else -> null
            }
        }
    }
}

class SmallSharpTaskException(val errorValue: Any?) : RuntimeException(ssAsString(errorValue))

object SmallSharpAsyncPools {
    val scheduler: ScheduledExecutorService = Executors.newScheduledThreadPool(2) { r ->
        Thread(r, "smallsharp-scheduler").apply { isDaemon = true }
    }
    val workers = Executors.newCachedThreadPool { r ->
        Thread(r, "smallsharp-worker").apply { isDaemon = true }
    }
    val httpClient: HttpClient = HttpClient.newBuilder()
        .connectTimeout(Duration.ofSeconds(15))
        .followRedirects(HttpClient.Redirect.NORMAL)
        .build()
}

class SmallSharpTask(val future: CompletableFuture<Any?>) {
    fun then(block: Any?): SmallSharpTask {
        val next = future.thenComposeAsync({ value ->
            val res = ssCallBlock(block, value)
            if (res is SmallSharpTask) res.future
            else CompletableFuture.completedFuture(res)
        }, SmallSharpAsyncPools.workers)
        return SmallSharpTask(next)
    }

    fun catchError(errorBlock: Any?): SmallSharpTask {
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
                        if (recovered is SmallSharpTask) {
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
        }, SmallSharpAsyncPools.workers)
        return SmallSharpTask(result)
    }

    fun finallyDo(cleanupBlock: Any?): SmallSharpTask {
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
        }, SmallSharpAsyncPools.workers)
        return SmallSharpTask(result)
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
        fun resolved(value: Any?): SmallSharpTask = SmallSharpTask(CompletableFuture.completedFuture(value))

        fun rejected(error: Any?): SmallSharpTask {
            val f = CompletableFuture<Any?>()
            f.completeExceptionally(SmallSharpTaskException(error))
            return SmallSharpTask(f)
        }

        fun delay(ms: Any?): SmallSharpTask {
            val delayMs = maxOf(0L, ssInt(ms).toLong())
            val f = CompletableFuture<Any?>()
            val scheduled = SmallSharpAsyncPools.scheduler.schedule({ f.complete(null) }, delayMs, TimeUnit.MILLISECONDS)
            f.whenComplete { _, _ -> if (f.isCancelled) scheduled.cancel(false) }
            return SmallSharpTask(f)
        }

        fun run(block: Any?): SmallSharpTask {
            val f = CompletableFuture.supplyAsync({ ssCallBlock(block) }, SmallSharpAsyncPools.workers)
            return SmallSharpTask(f)
        }

        fun all(items: Any?): SmallSharpTask {
            val list = ssCoerceList(items)
            val futures = list.map { it ->
                if (it is SmallSharpTask) it.future else CompletableFuture.completedFuture(it)
            }
            val combined = CompletableFuture.allOf(*futures.toTypedArray()).thenApply {
                futures.map { it.join() }
            }
            return SmallSharpTask(combined.thenApply { it as Any? })
        }

        fun unwrapThrowable(ex: Throwable): Throwable {
            var cur = ex
            while (cur is CompletionException && cur.cause != null) cur = cur.cause!!
            return cur
        }

        fun extractErrorValue(ex: Throwable): Any? {
            val root = unwrapThrowable(ex)
            return if (root is SmallSharpTaskException) (root.errorValue ?: root.message) else (root.message ?: root.toString())
        }
    }
}

object SmallSharpHttp {
    fun get(urlObj: Any?): SmallSharpTask {
        val url = ssAsString(urlObj)
        return try {
            val req = HttpRequest.newBuilder()
                .uri(URI.create(url))
                .timeout(Duration.ofSeconds(15))
                .GET()
                .build()
            val fut = SmallSharpAsyncPools.httpClient
                .sendAsync(req, HttpResponse.BodyHandlers.ofString())
                .thenApply<Any?> { resp ->
                    if (resp.statusCode() >= 400) {
                        throw SmallSharpTaskException("HTTP ${resp.statusCode()} ($url)")
                    }
                    resp.body()
                }
            SmallSharpTask(fut)
        } catch (ex: Throwable) {
            SmallSharpTask.rejected(ex.message ?: ex.toString())
        }
    }
}

sealed class SmallSharpCmd {
    object None : SmallSharpCmd() { override fun toString() = "Cmd none" }
    data class OfMsg(val msg: Any?) : SmallSharpCmd()
    data class Delay(val ms: Long, val key: String?, val msg: Any?) : SmallSharpCmd()
    data class Batch(val cmds: List<SmallSharpCmd>) : SmallSharpCmd()
    data class Cancel(val key: String) : SmallSharpCmd()
    data class Animate(val key: String) : SmallSharpCmd()
    data class RunTask(val task: SmallSharpTask, val key: String?, val onSuccess: Any?, val onError: Any?) : SmallSharpCmd()
    data class RunBlock(val work: Any?, val key: String?, val onSuccess: Any?, val onError: Any?) : SmallSharpCmd()

    companion object {
        fun ofMsg(msg: Any?): SmallSharpCmd = OfMsg(msg)
        fun delay(ms: Any?, msg: Any?, key: Any? = null): SmallSharpCmd =
            Delay(maxOf(0L, ssInt(ms).toLong()), key?.let { ssKeyString(it) }, msg)
        fun run(work: Any?, onSuccess: Any?, onError: Any?, key: Any? = null): SmallSharpCmd =
            RunBlock(work, key?.let { ssKeyString(it) }, onSuccess, onError)
        fun batch(items: Any?): SmallSharpCmd {
            val cmds = ssCoerceList(items).filterIsInstance<SmallSharpCmd>().filter { it !== None }
            return if (cmds.isEmpty()) None else Batch(cmds)
        }
        fun cancel(key: Any?): SmallSharpCmd = Cancel(ssKeyString(key))
        fun animate(key: Any?): SmallSharpCmd = Animate(ssKeyString(key))
    }
}

sealed class SmallSharpSub {
    object None : SmallSharpSub() { override fun toString() = "Sub none" }
    data class Batch(val subs: List<SmallSharpSub>) : SmallSharpSub()
    data class Every(val key: String, val ms: Long, val msg: Any?) : SmallSharpSub()

    fun flattenByKey(): Map<String, Every> {
        val acc = linkedMapOf<String, Every>()
        fun collect(s: SmallSharpSub) {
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
        fun every(key: Any?, ms: Any?, msg: Any?): SmallSharpSub {
            val rawKey = ssKeyString(key)
            val k = if (rawKey.isBlank()) "__sub_every" else rawKey
            return Every(k, maxOf(10L, ssInt(ms).toLong()), msg)
        }
        fun batch(items: Any?): SmallSharpSub {
            val subs = ssCoerceList(items).filterIsInstance<SmallSharpSub>().filter { it !== None }
            return if (subs.isEmpty()) None else Batch(subs)
        }
    }
}

data class SmallSharpTransition(val model: Any?, val cmd: SmallSharpCmd) {
    companion object {
        fun unwrap(value: Any?): Pair<Any?, SmallSharpCmd> =
            if (value is SmallSharpTransition) Pair(value.model, value.cmd) else Pair(value, SmallSharpCmd.None)
    }
}

fun ssWithCmd(model: Any?, cmd: Any?): SmallSharpTransition =
    SmallSharpTransition(model, cmd as? SmallSharpCmd ?: SmallSharpCmd.None)

fun ssTaskThen(task: Any?, fn: Any?): SmallSharpTask =
    ((task as? SmallSharpTask) ?: SmallSharpTask.resolved(task)).then(fn)

fun ssTaskCatch(task: Any?, fn: Any?): SmallSharpTask =
    ((task as? SmallSharpTask) ?: SmallSharpTask.resolved(task)).catchError(fn)

fun ssTaskFinally(task: Any?, fn: Any?): SmallSharpTask =
    ((task as? SmallSharpTask) ?: SmallSharpTask.resolved(task)).finallyDo(fn)

fun ssTaskCancel(task: Any?): Any? {
    if (task is SmallSharpTask) task.cancel()
    return task
}

fun ssTaskAwait(task: Any?): Any? =
    if (task is SmallSharpTask) task.awaitValue() else task

fun ssTaskToCmd(task: Any?, key: Any?, onSuccess: Any?, onError: Any?): SmallSharpCmd {
    val t = (task as? SmallSharpTask) ?: SmallSharpTask.resolved(task)
    val keyStr = key?.let { ssKeyString(it) }
    return SmallSharpCmd.RunTask(t, keyStr, onSuccess, onError)
}

class SmallSharpMVUStore(private val app: SmallSharpMVUApp) {
    private data class ActiveSubEntry(val ms: Long, val msgSig: String, val cancel: () -> Unit)

    private val lock = Any()
    private val disposed = AtomicBoolean(false)
    private val activeCmds = ConcurrentHashMap<String, () -> Unit>()
    private val activeSubs = ConcurrentHashMap<String, ActiveSubEntry>()
    private val listeners = mutableListOf<(Any?, SmallSharpWidget?) -> Unit>()

    var model: Any? = null
        private set

    init {
        val (initModel, initCmd) = SmallSharpTransition.unwrap(app.init())
        model = initModel
        reconcileSubscriptions(app.subscriptions(initModel))
        execute(initCmd)
    }

    fun subscribe(listener: (Any?, SmallSharpWidget?) -> Unit): () -> Unit {
        synchronized(lock) { listeners.add(listener) }
        return { synchronized(lock) { listeners.remove(listener) } }
    }

    fun dispatch(msg: Any?) {
        if (disposed.get()) return
        val nextCmd: SmallSharpCmd
        val nextSub: Any?
        val snapshotModel: Any?
        val snapshotListeners: List<(Any?, SmallSharpWidget?) -> Unit>
        val tree: SmallSharpWidget?
        synchronized(lock) {
            if (disposed.get()) return
            val (m, c) = SmallSharpTransition.unwrap(app.updateModel(msg, model))
            model = m
            nextCmd = c
            nextSub = app.subscriptions(model)
            snapshotModel = model
            tree = render()
            snapshotListeners = listeners.toList()
        }
        reconcileSubscriptions(nextSub)
        for (listener in snapshotListeners) {
            listener(snapshotModel, tree)
        }
        execute(nextCmd)
    }

    fun reconcileSubscriptions(rawSub: Any?) {
        if (disposed.get()) return
        val sub = rawSub as? SmallSharpSub ?: SmallSharpSub.None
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
            val future = SmallSharpAsyncPools.scheduler.scheduleAtFixedRate({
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

    fun execute(cmd: SmallSharpCmd) {
        if (disposed.get() || cmd === SmallSharpCmd.None) return
        when (cmd) {
            is SmallSharpCmd.None -> return
            is SmallSharpCmd.OfMsg -> SmallSharpAsyncPools.workers.submit { dispatch(cmd.msg) }
            is SmallSharpCmd.Batch -> cmd.cmds.forEach { execute(it) }
            is SmallSharpCmd.Cancel -> activeCmds.remove(cmd.key)?.invoke()
            is SmallSharpCmd.Animate -> { /* host chrome; no-op unless platform wires animationKey */ }
            is SmallSharpCmd.Delay -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                var cancelAction: () -> Unit = {}
                val scheduled = SmallSharpAsyncPools.scheduler.schedule({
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
            is SmallSharpCmd.RunBlock -> {
                val trackKey = cmd.key ?: "__anon_${UUID.randomUUID()}"
                val cancelled = AtomicBoolean(false)
                var cancelAction: () -> Unit = {}
                val submitted = SmallSharpAsyncPools.workers.submit {
                    try {
                        if (cancelled.get() || disposed.get()) return@submit
                        val value = ssCallBlock(cmd.work)
                        if (!cancelled.get() && !disposed.get() && cmd.onSuccess != null) {
                            val nextMsg = ssCallBlock(cmd.onSuccess, value)
                            if (!cancelled.get() && !disposed.get() && nextMsg != null) dispatch(nextMsg)
                        }
                    } catch (ex: Throwable) {
                        val root = SmallSharpTask.unwrapThrowable(ex)
                        if (root !is CancellationException && !cancelled.get() && !disposed.get() && cmd.onError != null) {
                            val errMsg = ssCallBlock(cmd.onError, SmallSharpTask.extractErrorValue(root))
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
            is SmallSharpCmd.RunTask -> {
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
                        val root = SmallSharpTask.unwrapThrowable(ex)
                        if (root !is CancellationException && cmd.onError != null) {
                            val errMsg = ssCallBlock(cmd.onError, SmallSharpTask.extractErrorValue(root))
                            if (!cancelled.get() && !disposed.get() && errMsg != null) dispatch(errMsg)
                        }
                    }
                }, SmallSharpAsyncPools.workers)
            }
        }
    }

    fun render(): SmallSharpWidget? {
        val dispatcher: (Any?) -> Any? = { msg ->
            dispatch(msg)
            null
        }
        return app.viewDispatch(model, dispatcher) as? SmallSharpWidget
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
    if (target is SmallSharpWidget) {
        target.props[key] = value
        return target
    }
    return target
}

fun ssWidgetFlag(target: Any?, flag: String): Any? {
    if (target is SmallSharpWidget) {
        target.props[flag] = true
        return target
    }
    return target
}

fun ssWidgetAdd(target: Any?, child: Any?): Any? {
    if (target is SmallSharpWidget && child is SmallSharpWidget) {
        target.children.add(child)
        return target
    }
    return target
}

fun ssWidgetSetChild(target: Any?, index: Int, child: Any?): Any? {
    if (target is SmallSharpWidget && child is SmallSharpWidget) {
        while (target.children.size <= index) {
            target.children.add(SmallSharpWidget(""))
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
    is SmallSharpSymbol -> key.name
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
    is SmallSharpSymbol -> value.toString()
    is Int -> value.toString()
    is Double -> value.toString()
    is Boolean -> if (value) "true" else "false"
    else -> value.toString()
}

fun ssConcat(lhs: Any?, rhs: Any?): String = ssAsString(lhs) + ssAsString(rhs)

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

fun ssEq(lhs: Any?, rhs: Any?): Boolean {
    if (lhs == null && rhs == null) return true
    if (lhs == null || rhs == null) return false
    if (lhs === rhs) return true
    if (lhs is SmallSharpOption && rhs is SmallSharpOption) {
        if (lhs.isSome != rhs.isSome) return false
        return !lhs.isSome || ssEq(lhs.value, rhs.value)
    }
    if (lhs is SmallSharpResult && rhs is SmallSharpResult) {
        if (lhs.isOk != rhs.isOk) return false
        return if (lhs.isOk) ssEq(lhs.value, rhs.value) else ssEq(lhs.error, rhs.error)
    }
    if (lhs is SmallSharpSymbol && rhs is SmallSharpSymbol) return lhs == rhs
    if (lhs is String && rhs is String) return lhs == rhs
    if (lhs is Int && rhs is Int) return lhs == rhs
    if (lhs is Double && rhs is Double) return lhs == rhs
    if (lhs is Number && rhs is Number) return lhs.toDouble() == rhs.toDouble()
    if (lhs is Boolean && rhs is Boolean) return lhs == rhs
    return ssAsString(lhs) == ssAsString(rhs)
}

fun ssLt(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) < ssDouble(rhs)
fun ssGt(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) > ssDouble(rhs)
fun ssLe(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) <= ssDouble(rhs)
fun ssGe(lhs: Any?, rhs: Any?): Boolean = ssDouble(lhs) >= ssDouble(rhs)

@Suppress("UNCHECKED_CAST")
fun ssCallBlock(block: Any?): Any? = when (block) {
    is SmallSharpOption -> if (block.isSome) block.value else null
    is SmallSharpResult -> if (block.isOk) block.value else null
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
    if (subject is SmallSharpOption) {
        val tag = if (subject.isSome) "some" else "none"
        for ((pattern, branch) in cases) {
            if (pattern is SmallSharpSymbol && pattern.name == tag) {
                return if (subject.isSome) ssCallBlock(branch, subject.value) else ssCallBlock(branch)
            }
        }
    } else if (subject is SmallSharpResult) {
        val tag = if (subject.isOk) "ok" else "error"
        for ((pattern, branch) in cases) {
            if (pattern is SmallSharpSymbol && pattern.name == tag) {
                return if (subject.isOk) ssCallBlock(branch, subject.value) else ssCallBlock(branch, subject.error)
            }
        }
    }
    var wildcard: Any? = null
    for ((pattern, branch) in cases) {
        if (pattern is SmallSharpSymbol && pattern.name == "_") {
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
// SmallSharp F#-Style Monads & Computation Expressions
// =========================================================================

class SmallSharpOption private constructor(val isSome: Boolean, val value: Any?) {
    companion object {
        val none: SmallSharpOption = SmallSharpOption(false, null)
        fun some(value: Any?): SmallSharpOption = SmallSharpOption(true, value)
        fun ofNullable(value: Any?): SmallSharpOption = if (value == null) none else some(value)
    }
    override fun toString(): String = if (isSome) "Some(${ssAsString(value)})" else "None"
}

class SmallSharpResult private constructor(val isOk: Boolean, val value: Any?, val error: Any?) {
    companion object {
        fun ok(value: Any?): SmallSharpResult = SmallSharpResult(true, value, null)
        fun error(err: Any?): SmallSharpResult = SmallSharpResult(false, null, err)
    }
    override fun toString(): String = if (isOk) "Ok(${ssAsString(value)})" else "Error(${ssAsString(error)})"
}

open class ComputationBuilder : SmallSharpObject() {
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
        return if (opt.isSome) ssCallBlock(fn, opt.value) else SmallSharpOption.none
    }
    override fun `return`(value: Any?): Any? = SmallSharpOption.some(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceOption(m)
    override fun zero(): Any? = SmallSharpOption.none
    override fun combineWith(first: Any?, secondBlock: Any?): Any? {
        val opt = ssCoerceOption(first)
        return if (opt.isSome) opt else ssCallBlock(secondBlock)
    }
    override fun mergeWithDo(first: Any?, second: Any?, fn: Any?): Any? {
        val o1 = ssCoerceOption(first)
        val o2 = ssCoerceOption(second)
        return if (o1.isSome && o2.isSome) ssCallBlock(fn, o1.value, o2.value) else SmallSharpOption.none
    }
    override fun forDo(collection: Any?, bodyBlock: Any?): Any? {
        var last: Any? = SmallSharpOption.some(null)
        for (item in ssCoerceList(collection)) {
            val step = ssCallBlock(bodyBlock, item)
            if (step is SmallSharpOption && !step.isSome) return SmallSharpOption.none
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
    override fun `return`(value: Any?): Any? = SmallSharpResult.ok(value)
    override fun returnFrom(m: Any?): Any? = ssCoerceResult(m)
    override fun zero(): Any? = SmallSharpResult.ok(null)
    override fun combineWith(first: Any?, secondBlock: Any?): Any? {
        if (first is SmallSharpResult && !first.isOk) return first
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
        var last: Any? = SmallSharpResult.ok(null)
        for (item in ssCoerceList(collection)) {
            val step = ssCallBlock(bodyBlock, item)
            if (step is SmallSharpResult && !step.isOk) return step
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

fun ssCoerceOption(value: Any?): SmallSharpOption = when (value) {
    is SmallSharpOption -> value
    null -> SmallSharpOption.none
    else -> SmallSharpOption.some(value)
}

fun ssCoerceResult(value: Any?): SmallSharpResult = when (value) {
    is SmallSharpResult -> value
    else -> SmallSharpResult.ok(value)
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

fun ssIsSome(x: Any?): Boolean = (x as? SmallSharpOption)?.isSome ?: false
fun ssIsNone(x: Any?): Boolean = (x as? SmallSharpOption)?.let { !it.isSome } ?: (x == null)
fun ssIsOk(x: Any?): Boolean = (x as? SmallSharpResult)?.isOk ?: false
fun ssIsError(x: Any?): Boolean = (x as? SmallSharpResult)?.let { !it.isOk } ?: false
fun ssErrorValue(x: Any?): Any? = (x as? SmallSharpResult)?.error

fun ssDefaultValue(x: Any?, fallback: Any?): Any? = when (x) {
    is SmallSharpOption -> if (x.isSome) x.value else fallback
    is SmallSharpResult -> if (x.isOk) x.value else fallback
    else -> x ?: fallback
}

fun ssDefaultWith(x: Any?, fn: Any?): Any? = when (x) {
    is SmallSharpOption -> if (x.isSome) x.value else ssCallBlock(fn)
    is SmallSharpResult -> if (x.isOk) x.value else ssCallBlock(fn, x.error)
    else -> x ?: ssCallBlock(fn)
}

fun ssMap(x: Any?, fn: Any?): Any? = when (x) {
    is SmallSharpOption -> if (x.isSome) SmallSharpOption.some(ssCallBlock(fn, x.value)) else SmallSharpOption.none
    is SmallSharpResult -> if (x.isOk) SmallSharpResult.ok(ssCallBlock(fn, x.value)) else x
    is List<*> -> x.map { ssCallBlock(fn, it) }
    else -> x
}

fun ssMapError(x: Any?, fn: Any?): Any? =
    if (x is SmallSharpResult && !x.isOk) SmallSharpResult.error(ssCallBlock(fn, x.error)) else x

fun ssBind(x: Any?, fn: Any?): Any? = when (x) {
    is SmallSharpOption -> if (x.isSome) ssCoerceOption(ssCallBlock(fn, x.value)) else SmallSharpOption.none
    is SmallSharpResult -> if (x.isOk) ssCoerceResult(ssCallBlock(fn, x.value)) else x
    is List<*> -> ssFlatMap(x, fn)
    else -> x
}

fun ssFilter(x: Any?, fn: Any?): Any? = when (x) {
    is SmallSharpOption -> if (x.isSome && ssBool(ssCallBlock(fn, x.value))) x else SmallSharpOption.none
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

open class CounterApp : SmallSharpMVUApp() {

    override fun init(): Any? {
        return ssDict(listOf(SmallSharpSymbol("count") to 0, SmallSharpSymbol("step") to 1))
    }

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var count: Any? = null
        var step: Any? = null
        count = ssAt(model, SmallSharpSymbol("count"))
        step = ssAt(model, SmallSharpSymbol("step"))
        if (ssBool(ssEq(msg, SmallSharpSymbol("increment")))) {
            return ssAtPutImmutable(model, SmallSharpSymbol("count"), ssAdd(count, step))
        }
        if (ssBool(ssEq(msg, SmallSharpSymbol("decrement")))) {
            return ssAtPutImmutable(model, SmallSharpSymbol("count"), ssSub(count, step))
        }
        return model
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = SmallSharpWidget("VerticalStack"); ssWidgetProp(_r1, "text", ssAsString(ssAt(model, SmallSharpSymbol("count")))); ssWidgetProp(_r1, "spacing", 16); ssWidgetProp(_r1, "padding", 24); ssWidgetProp(_r1, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("decrement")) }); ssWidgetAdd(_r1, run { val _r2: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r2, "text", ssConcat("Count: ", ssAsString(ssAt(model, SmallSharpSymbol("count"))))); ssWidgetProp(_r2, "fontSize", 28); ssWidgetFlag(_r2, "bold"); _r2 }); ssWidgetAdd(_r1, run { val _r3: Any? = SmallSharpWidget("HorizontalStack"); ssWidgetProp(_r3, "spacing", 20); ssWidgetAdd(_r3, run { val _r4: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r4, "text", "-"); ssWidgetProp(_r4, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("decrement")) }); _r4 }); ssWidgetAdd(_r3, run { val _r5: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r5, "text", "+"); ssWidgetProp(_r5, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("increment")) }); _r5 }); _r3 }); _r1 }
    }
}

open class TodoApp : SmallSharpMVUApp() {

    override fun init(): Any? {
        return ssDict(listOf(SmallSharpSymbol("items") to listOf<Any?>("Design SmallSharp AST", "Extract Native Project", "Ship Zero-Bridge App")))
    }

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var items: Any? = null
        items = ssAt(model, SmallSharpSymbol("items"))
        return ssMatch(msg, listOf(SmallSharpSymbol("addSample") to { ssAtPutImmutable(model, SmallSharpSymbol("items"), ssAddImmutable(items, "New Task Item")) }, SmallSharpSymbol("removeLast") to { ssAtPutImmutable(model, SmallSharpSymbol("items"), ssRemoveAtImmutable(items, ssSize(items))) }, SmallSharpSymbol("_") to { model }))
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = SmallSharpWidget("VerticalStack"); ssWidgetProp(_r1, "spacing", 14); ssWidgetProp(_r1, "padding", 20); ssWidgetAdd(_r1, run { val _r2: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r2, "text", "SmallSharp Todo List"); ssWidgetProp(_r2, "fontSize", 24); ssWidgetFlag(_r2, "bold") }); ssWidgetAdd(_r1, run { val _r3: Any? = SmallSharpWidget("HorizontalStack"); ssWidgetProp(_r3, "spacing", 10); ssWidgetAdd(_r3, run { val _r4: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r4, "text", "+ Add Task"); ssWidgetProp(_r4, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("addSample")) }) }); ssWidgetAdd(_r3, run { val _r5: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r5, "text", "Remove Last"); ssWidgetProp(_r5, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("removeLast")) }) }); _r3 }); ssWidgetAdd(_r1, run { val _r6: Any? = SmallSharpWidget("ListView"); ssWidgetProp(_r6, "items", ssAt(model, SmallSharpSymbol("items"))); ssWidgetProp(_r6, "spacing", 8) }); _r1 }
    }
}

open class CheckoutService : SmallSharpObject() {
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
        return run { val _r1: Any? = super.viewDispatch(model, dispatch); ssWidgetProp(_r1, "backgroundColor", SmallSharpSymbol("blue")); _r1 }
    }
}

open class AsyncDemoApp : SmallSharpMVUApp() {

    override fun init(): Any? {
        return ssDict(listOf(SmallSharpSymbol("status") to "Idle", SmallSharpSymbol("ticks") to 0, SmallSharpSymbol("response") to "Click Start Timer or Fetch HTTP"))
    }

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var rawType: Any? = null
        var msgType: Any? = null
        rawType = ssAt(msg, SmallSharpSymbol("type"))
        msgType = (if (ssBool(ssEq(rawType, null))) ssCallBlock({ msg }) else ssCallBlock({ rawType }))
        return ssMatch(msgType, listOf(SmallSharpSymbol("startTimer") to { ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Timer running (800ms)..."), SmallSharpCmd.delay(800, SmallSharpSymbol("timerDone"), SmallSharpSymbol("timer"))) }, SmallSharpSymbol("timerDone") to { ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Timer completed"), SmallSharpSymbol("ticks"), ssAdd(ssAt(model, SmallSharpSymbol("ticks")), 1)) }, SmallSharpSymbol("fetchHttp") to { ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Fetching https://httpbin.org/uuid ..."), ssTaskToCmd(SmallSharpHttp.get("https://httpbin.org/uuid"), SmallSharpSymbol("fetchHttp"), { body: Any? -> ssDict(listOf(SmallSharpSymbol("type") to SmallSharpSymbol("httpLoaded"), SmallSharpSymbol("payload") to body)) }, { err: Any? -> ssDict(listOf(SmallSharpSymbol("type") to SmallSharpSymbol("httpFailed"), SmallSharpSymbol("error") to err)) })) }, SmallSharpSymbol("httpLoaded") to { ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("status"), "HTTP Loaded"), SmallSharpSymbol("response"), ssAt(msg, SmallSharpSymbol("payload"))) }, SmallSharpSymbol("httpFailed") to { ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("status"), "HTTP Error"), SmallSharpSymbol("response"), ssAt(msg, SmallSharpSymbol("error"))) }, SmallSharpSymbol("cancelAll") to { ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Cancelled in-flight commands"), SmallSharpCmd.batch(listOf<Any?>(SmallSharpCmd.cancel(SmallSharpSymbol("timer")), SmallSharpCmd.cancel(SmallSharpSymbol("fetchHttp"))))) }, SmallSharpSymbol("_") to { model }))
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = SmallSharpWidget("VerticalStack"); ssWidgetProp(_r1, "spacing", 14); ssWidgetProp(_r1, "padding", 20); ssWidgetAdd(_r1, run { val _r2: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r2, "text", "SmallSharp Async MVU Demo"); ssWidgetProp(_r2, "fontSize", 24); ssWidgetFlag(_r2, "bold") }); ssWidgetAdd(_r1, run { val _r3: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r3, "text", ssConcat("Status: ", ssAsString(ssAt(model, SmallSharpSymbol("status"))))); ssWidgetProp(_r3, "fontSize", 16) }); ssWidgetAdd(_r1, run { val _r4: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r4, "text", ssConcat("Completed Timers: ", ssAsString(ssAt(model, SmallSharpSymbol("ticks"))))); ssWidgetProp(_r4, "fontSize", 16) }); ssWidgetAdd(_r1, run { val _r5: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r5, "text", ssConcat("Response: ", ssAsString(ssAt(model, SmallSharpSymbol("response"))))); ssWidgetProp(_r5, "fontSize", 14) }); ssWidgetAdd(_r1, run { val _r6: Any? = SmallSharpWidget("HorizontalStack"); ssWidgetProp(_r6, "spacing", 10); ssWidgetAdd(_r6, run { val _r7: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r7, "text", "Start Timer (800ms)"); ssWidgetProp(_r7, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("startTimer")) }) }); ssWidgetAdd(_r6, run { val _r8: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r8, "text", "Fetch HTTP"); ssWidgetProp(_r8, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("fetchHttp")) }) }); ssWidgetAdd(_r6, run { val _r9: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r9, "text", "Cancel Active"); ssWidgetProp(_r9, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("cancelAll")) }) }); _r6 }); _r1 }
    }
}

open class AsyncTimerApp : SmallSharpMVUApp() {

    override fun init(): Any? {
        return ssDict(listOf(SmallSharpSymbol("running") to false, SmallSharpSymbol("seconds") to 0, SmallSharpSymbol("banner") to "Ready", SmallSharpSymbol("result") to "None"))
    }

    override fun subscriptions(model: Any?): Any? {
        if (ssBool(ssAt(model, SmallSharpSymbol("running")))) {
            return SmallSharpSub.every(SmallSharpSymbol("clock"), 1000, SmallSharpSymbol("tick"))
        }
        return SmallSharpSub.None
    }

    override fun updateModel(msg: Any?, model: Any?): Any? {
        var rawType: Any? = null
        var msgType: Any? = null
        rawType = ssAt(msg, SmallSharpSymbol("type"))
        msgType = (if (ssBool(ssEq(rawType, null))) ssCallBlock({ msg }) else ssCallBlock({ rawType }))
        return ssMatch(msgType, listOf(SmallSharpSymbol("toggle") to { var nextRunning: Any? = null; nextRunning = (if (ssBool(ssAt(model, SmallSharpSymbol("running")))) ssCallBlock({ false }) else ssCallBlock({ true })); ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("running"), nextRunning), SmallSharpSymbol("banner"), (if (ssBool(nextRunning)) ssCallBlock({ "Timer running" }) else ssCallBlock({ "Timer paused" }))) }, SmallSharpSymbol("tick") to { ssAtPutImmutable(model, SmallSharpSymbol("seconds"), ssAdd(ssAt(model, SmallSharpSymbol("seconds")), 1)) }, SmallSharpSymbol("runJob") to { ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("banner"), "Computing in background..."), SmallSharpCmd.run({ ssMul(ssAdd(100, 25), 4) }, { `val`: Any? -> ssDict(listOf(SmallSharpSymbol("type") to SmallSharpSymbol("jobDone"), SmallSharpSymbol("value") to `val`)) }, { err: Any? -> ssDict(listOf(SmallSharpSymbol("type") to SmallSharpSymbol("jobFailed"), SmallSharpSymbol("error") to err)) }, SmallSharpSymbol("compute"))) }, SmallSharpSymbol("jobDone") to { ssWithCmd(ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("result"), ssAsString(ssAt(msg, SmallSharpSymbol("value")))), SmallSharpSymbol("banner"), "Background job finished"), SmallSharpCmd.delay(1200, SmallSharpSymbol("clearBanner"))) }, SmallSharpSymbol("jobFailed") to { ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("result"), ssAsString(ssAt(msg, SmallSharpSymbol("error")))), SmallSharpSymbol("banner"), "Background job failed") }, SmallSharpSymbol("cancelJob") to { ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("banner"), "Cancelled background job"), SmallSharpCmd.batch(listOf<Any?>(SmallSharpCmd.cancel(SmallSharpSymbol("compute")), SmallSharpCmd.delay(600, SmallSharpSymbol("clearBanner"))))) }, SmallSharpSymbol("clearBanner") to { ssAtPutImmutable(model, SmallSharpSymbol("banner"), "Ready") }, SmallSharpSymbol("_") to { model }))
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = SmallSharpWidget("VerticalStack"); ssWidgetProp(_r1, "spacing", 14); ssWidgetProp(_r1, "padding", 20); ssWidgetAdd(_r1, run { val _r2: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r2, "text", "SmallSharp Multitasking (Cmd + Sub)"); ssWidgetProp(_r2, "fontSize", 22); ssWidgetFlag(_r2, "bold") }); ssWidgetAdd(_r1, run { val _r3: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r3, "text", ssConcat("Elapsed Seconds: ", ssAsString(ssAt(model, SmallSharpSymbol("seconds"))))); ssWidgetProp(_r3, "fontSize", 18) }); ssWidgetAdd(_r1, run { val _r4: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r4, "text", ssConcat("Banner: ", ssAsString(ssAt(model, SmallSharpSymbol("banner"))))); ssWidgetProp(_r4, "fontSize", 15) }); ssWidgetAdd(_r1, run { val _r5: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r5, "text", ssConcat("Last Job Result: ", ssAsString(ssAt(model, SmallSharpSymbol("result"))))); ssWidgetProp(_r5, "fontSize", 15) }); ssWidgetAdd(_r1, run { val _r6: Any? = SmallSharpWidget("HorizontalStack"); ssWidgetProp(_r6, "spacing", 10); ssWidgetAdd(_r6, run { val _r7: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r7, "text", "Start / Pause Timer"); ssWidgetProp(_r7, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("toggle")) }) }); ssWidgetAdd(_r6, run { val _r8: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r8, "text", "Run Background Job"); ssWidgetProp(_r8, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("runJob")) }) }); ssWidgetAdd(_r6, run { val _r9: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r9, "text", "Cancel Job"); ssWidgetProp(_r9, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("cancelJob")) }) }); _r6 }); _r1 }
    }
}

open class FlyoutMenuApp : SmallSharpMVUApp() {

    override fun init(): Any? {
        return ssDict(listOf(SmallSharpSymbol("menuOpen") to false, SmallSharpSymbol("page") to "Home"))
    }

    override fun updateModel(msg: Any?, model: Any?): Any? {
        return ssMatch(msg, listOf(SmallSharpSymbol("toggleMenu") to { ssAtPutImmutable(model, SmallSharpSymbol("menuOpen"), (if (ssBool(ssAt(model, SmallSharpSymbol("menuOpen")))) ssCallBlock({ false }) else ssCallBlock({ true }))) }, SmallSharpSymbol("closeMenu") to { ssAtPutImmutable(model, SmallSharpSymbol("menuOpen"), false) }, SmallSharpSymbol("showHome") to { ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("page"), "Home"), SmallSharpSymbol("menuOpen"), false) }, SmallSharpSymbol("showSettings") to { ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("page"), "Settings"), SmallSharpSymbol("menuOpen"), false) }, SmallSharpSymbol("_") to { model }))
    }

    override fun viewDispatch(model: Any?, dispatch: Any?): Any? {
        return run { val _r1: Any? = SmallSharpWidget("Flyout"); ssWidgetProp(_r1, "isOpen", ssAt(model, SmallSharpSymbol("menuOpen"))); ssWidgetProp(_r1, "paneWidth", 250); ssWidgetProp(_r1, "onDismiss", { ssCallBlock(dispatch, SmallSharpSymbol("closeMenu")) }); ssWidgetSetChild(_r1, 0, run { val _r2: Any? = SmallSharpWidget("VerticalStack"); ssWidgetProp(_r2, "spacing", 12); ssWidgetProp(_r2, "padding", 16); ssWidgetProp(_r2, "backgroundColor", "#1E1E2E"); ssWidgetAdd(_r2, run { val _r3: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r3, "text", "Menu"); ssWidgetProp(_r3, "fontSize", 20); ssWidgetFlag(_r3, "bold"); _r3 }); ssWidgetAdd(_r2, run { val _r4: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r4, "text", "Home"); ssWidgetProp(_r4, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("showHome")) }); _r4 }); ssWidgetAdd(_r2, run { val _r5: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r5, "text", "Settings"); ssWidgetProp(_r5, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("showSettings")) }); _r5 }); _r2 }); ssWidgetSetChild(_r1, 1, run { val _r6: Any? = SmallSharpWidget("VerticalStack"); ssWidgetProp(_r6, "spacing", 14); ssWidgetProp(_r6, "padding", 20); ssWidgetAdd(_r6, run { val _r7: Any? = SmallSharpWidget("Button"); ssWidgetProp(_r7, "text", "Open menu"); ssWidgetProp(_r7, "onTap", { ssCallBlock(dispatch, SmallSharpSymbol("toggleMenu")) }); _r7 }); ssWidgetAdd(_r6, run { val _r8: Any? = SmallSharpWidget("Label"); ssWidgetProp(_r8, "text", ssConcat("Page: ", ssAsString(ssAt(model, SmallSharpSymbol("page"))))); ssWidgetProp(_r8, "fontSize", 22); ssWidgetFlag(_r8, "bold"); _r8 }); _r6 }); _r1 }
    }
}

