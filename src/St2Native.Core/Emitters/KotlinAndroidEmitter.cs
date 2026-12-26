using System.Text;
using St2Native.Core.Ast;
using St2Native.Core.Project;

namespace St2Native.Core.Emitters;

/// <summary>
/// Emits a Gradle Android (Jetpack Compose) host under Generated/&lt;Project&gt;/KotlinAndroid/.
/// Reuses the same MVU/runtime .kt produced by <see cref="KotlinEmitter"/>.
/// </summary>
public static class KotlinAndroidEmitter
{
    public static void WriteProject(
        string androidDir,
        string projectKtSource,
        IReadOnlyList<ClassNode> classes,
        ResolvedProjectSpec? spec,
        NativeEmissionMode mode = NativeEmissionMode.Existing,
        StandaloneArchitecture standaloneArch = StandaloneArchitecture.Mvu,
        IReadOnlyList<KotlinEmitFile>? kotlinFiles = null)
    {
        var projectName = spec?.Definition.Name ?? "TalkDSLApp";
        var entryClass = spec?.Definition.EntryClass
            ?? classes.FirstOrDefault(c => IsMvu(classes, c))?.Name
            ?? "CounterApp";
        var standalone = EmissionModeHelpers.IsStandalone(mode);
        var nativeCompose = EmissionModeHelpers.IsNativeCompose(mode);
        var viewModelHost = (standalone || nativeCompose) && StandaloneArchitectureHelpers.UsesViewModelHost(standaloneArch);
        var appId = nativeCompose
            ? NativeComposeBrand.AppIdFor(projectName)
            : standalone
                ? StandaloneKotlinBrand.AppIdFor(projectName)
                : "com.talkdsl." + Sanitize(projectName);
        // Gradle namespace is the Android component package. `.MainActivity` in the
        // manifest resolves against this value, so it must match the Kotlin package.
        var androidNamespace = nativeCompose
            ? NativeComposeBrand.PackageFor(projectName)
            : standalone
                ? StandaloneKotlinBrand.PackageFor(projectName)
                : "com.talkdsl.generated";
        var pkgRel = nativeCompose
            ? NativeComposeBrand.JavaSourceRelativePath(projectName)
            : standalone
                ? StandaloneKotlinBrand.JavaSourceRelativePath(projectName)
                : Path.Combine("com", "talkdsl", "generated");

        // Drop stale package trees when switching Existing ↔ Standalone (or renaming the app).
        // Otherwise Gradle can pick up an old com.talkdsl.generated MainActivity beside the new one.
        var javaRoot = Path.Combine(androidDir, "app", "src", "main", "java");
        if (Directory.Exists(javaRoot))
        {
            foreach (var stale in Directory.GetDirectories(javaRoot))
            {
                try { Directory.Delete(stale, recursive: true); }
                catch { /* best-effort; next write still targets pkgRel */ }
            }
        }

        var srcDir = Path.Combine(javaRoot, pkgRel);
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(Path.Combine(androidDir, "app", "src", "main", "res", "values"));
        Directory.CreateDirectory(Path.Combine(androidDir, "gradle", "wrapper"));

        string MaybeScrub(string text) =>
            standalone ? StandaloneKotlinBrand.Scrub(text, projectName) : text;

        if (nativeCompose)
        {
            if (kotlinFiles is not { Count: > 0 })
                throw new InvalidOperationException("Native Compose emit produced no Kotlin files.");
            foreach (var file in kotlinFiles)
            {
                var path = Path.Combine(srcDir, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, file.Contents);
            }
            File.WriteAllText(
                Path.Combine(androidDir, "app", "src", "main", "AndroidManifest.xml"),
                EmitManifest(androidNamespace));
            File.WriteAllText(Path.Combine(androidDir, "app", "src", "main", "res", "values", "strings.xml"),
                $"<resources><string name=\"app_name\">{EscapeXml(projectName)}</string></resources>\n");
            File.WriteAllText(Path.Combine(androidDir, "settings.gradle.kts"), EmitSettings(projectName));
            File.WriteAllText(Path.Combine(androidDir, "build.gradle.kts"), EmitRootBuild());
            File.WriteAllText(Path.Combine(androidDir, "app", "build.gradle.kts"), EmitAppBuild(appId, androidNamespace, viewModelHost: true));
            File.WriteAllText(Path.Combine(androidDir, "gradle.properties"),
                "org.gradle.jvmargs=-Xmx2048m -Dfile.encoding=UTF-8\nandroid.useAndroidX=true\nkotlin.code.style=official\n");
            WriteLocalProperties(androidDir, scrubBanner: true);
            WriteGradleWrapper(androidDir);
            return;
        }

        if (kotlinFiles is { Count: > 0 })
        {
            foreach (var file in kotlinFiles)
            {
                var path = Path.Combine(srcDir, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var body = file.RelativePath.Equals("Runtime.kt", StringComparison.Ordinal)
                    ? AdaptKotlinSourceForAndroid(file.Contents, projectName)
                    : file.Contents;
                File.WriteAllText(path, MaybeScrub(body));
            }
        }
        else
        {
            File.WriteAllText(
                Path.Combine(srcDir, $"{projectName}.kt"),
                MaybeScrub(AdaptKotlinSourceForAndroid(projectKtSource, projectName)));
        }

        var appFactory = EmitAppFactory(classes);
        var mainActivity = EmitMainActivity(entryClass, projectName, viewModelHost);
        File.WriteAllText(Path.Combine(srcDir, "AppFactory.kt"), MaybeScrub(appFactory));
        File.WriteAllText(Path.Combine(srcDir, "MainActivity.kt"), MaybeScrub(mainActivity));
        IEnumerable<string> appSources = kotlinFiles is { Count: > 0 }
            ? kotlinFiles.Select(f => f.Contents)
            : [projectKtSource];
        var otherSources = appSources.Append(appFactory).Append(mainActivity).ToList();
        var composeWidgets = WidgetRuntimePruner.PruneKotlin(
            EmitComposeWidgets(), WidgetRuntimePruner.KindsUsed(otherSources), otherSources);
        File.WriteAllText(Path.Combine(srcDir, "ComposeWidgets.kt"), MaybeScrub(composeWidgets));
        File.WriteAllText(
            Path.Combine(androidDir, "app", "src", "main", "AndroidManifest.xml"),
            EmitManifest(androidNamespace));
        File.WriteAllText(Path.Combine(androidDir, "app", "src", "main", "res", "values", "strings.xml"),
            $"<resources><string name=\"app_name\">{EscapeXml(projectName)}</string></resources>\n");
        File.WriteAllText(Path.Combine(androidDir, "settings.gradle.kts"), EmitSettings(projectName));
        File.WriteAllText(Path.Combine(androidDir, "build.gradle.kts"), EmitRootBuild());
        File.WriteAllText(Path.Combine(androidDir, "app", "build.gradle.kts"), MaybeScrub(EmitAppBuild(appId, androidNamespace, viewModelHost)));
        File.WriteAllText(Path.Combine(androidDir, "gradle.properties"),
            "org.gradle.jvmargs=-Xmx2048m -Dfile.encoding=UTF-8\nandroid.useAndroidX=true\nkotlin.code.style=official\n");
        WriteLocalProperties(androidDir, scrubBanner: standalone);
        WriteGradleWrapper(androidDir);
    }

    /// <summary>
    /// Writes sdk.dir so Gradle works when ANDROID_HOME is unset (common for GUI-launched Deploy).
    /// </summary>
    private static void WriteLocalProperties(string androidDir, bool scrubBanner = false)
    {
        var sdk = ResolveAndroidSdkPath();
        if (sdk is null)
            return;
        // Gradle local.properties uses forward slashes / escaped Windows paths.
        var sdkDir = sdk.Replace("\\", "/", StringComparison.Ordinal).Replace(":", "\\:", StringComparison.Ordinal);
        var banner = scrubBanner
            ? "## Local SDK path — do not commit.\n"
            : "## Generated by TalkDSL — do not commit machine-specific paths.\n";
        File.WriteAllText(
            Path.Combine(androidDir, "local.properties"),
            $"{banner}sdk.dir={sdkDir}\n");
    }

    private static string? ResolveAndroidSdkPath()
    {
        var env = Environment.GetEnvironmentVariable("ANDROID_HOME")
                  ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
            return env;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var mac = Path.Combine(home, "Library", "Android", "sdk");
        if (Directory.Exists(mac)) return mac;
        var win = Path.Combine(home, "AppData", "Local", "Android", "Sdk");
        if (Directory.Exists(win)) return win;
        return null;
    }

    private static bool IsMvu(IReadOnlyList<ClassNode> classes, ClassNode c)
    {
        var cur = c;
        var guard = 0;
        while (cur is not null && guard++ < 32)
        {
            if (cur.SuperclassName == "SmalltalkMVUApp")
                return true;
            cur = classes.FirstOrDefault(x => x.Name == cur.SuperclassName);
        }
        return false;
    }

    /// <summary>
    /// Android lacks java.net.http; rewrite JVM HTTP + DevInspector to HttpURLConnection / no-op stubs.
    /// </summary>
    private static string AdaptKotlinSourceForAndroid(string source, string? projectName = null)
    {
        var s = source;
        s = s.Replace("import java.net.http.HttpClient\n", "", StringComparison.Ordinal);
        s = s.Replace("import java.net.http.HttpRequest\n", "", StringComparison.Ordinal);
        s = s.Replace("import java.net.http.HttpResponse\n", "", StringComparison.Ordinal);
        s = s.Replace("import java.net.URI\n", "import java.net.HttpURLConnection\nimport java.net.URL\n", StringComparison.Ordinal);

        // Drop HttpClient field from async pools.
        s = RegexReplace(s,
            @"val httpClient: HttpClient = HttpClient\.newBuilder\(\)[\s\S]*?\.build\(\)\n",
            "");

        // Launcher: Intent.ACTION_VIEW from the host context instead of a desktop `open` process.
        if (System.Text.RegularExpressions.Regex.IsMatch(
                s, @"object TalkDSLLauncher \{[\s\S]*?\n\}\n\nobject TalkDSLHttp"))
        {
            s = RegexReplace(s,
                @"object TalkDSLLauncher \{[\s\S]*?\n\}\n\nobject TalkDSLHttp",
                AndroidLauncherObject + "\n\nobject TalkDSLHttp");
        }
        else if (System.Text.RegularExpressions.Regex.IsMatch(
                     s, @"object UrlLauncher \{[\s\S]*?\n\}\n\nobject HttpBridge"))
        {
            s = RegexReplace(s,
                @"object UrlLauncher \{[\s\S]*?\n\}\n\nobject HttpBridge",
                StandaloneKotlinBrand.Scrub(AndroidLauncherObject, projectName) + "\n\nobject HttpBridge");
        }

        // Replace HTTP object (TalkDSL or Standalone-scrubbed names).
        if (System.Text.RegularExpressions.Regex.IsMatch(
                s, @"object TalkDSLHttp \{[\s\S]*?\n\}\n\nsealed class TalkDSLCmd"))
        {
            s = RegexReplace(s,
                @"object TalkDSLHttp \{[\s\S]*?\n\}\n\nsealed class TalkDSLCmd",
                AndroidHttpObject + "\n\nsealed class TalkDSLCmd");
        }
        else if (System.Text.RegularExpressions.Regex.IsMatch(
                     s, @"object HttpBridge \{[\s\S]*?\n\}\n\nsealed class AppCmd"))
        {
            s = RegexReplace(s,
                @"object HttpBridge \{[\s\S]*?\n\}\n\nsealed class AppCmd",
                StandaloneKotlinBrand.Scrub(AndroidHttpObject, projectName) + "\n\nsealed class AppCmd");
        }

        // Replace DevInspector with Android-safe stub (OkHttp-free; browser resume via LAN can come later).
        // PureNative/Release omit the JVM inspector object — still emit the Android stub so
        // MainActivity's connect() call compiles.
        if (System.Text.RegularExpressions.Regex.IsMatch(
                s,
                @"object (TalkDSLDevInspector|DevInspector) \{[\s\S]*\}\s*\z",
                System.Text.RegularExpressions.RegexOptions.Multiline))
        {
            s = RegexReplace(s,
                @"object (TalkDSLDevInspector|DevInspector) \{[\s\S]*\}\s*\z",
                AndroidDevInspectorStub);
        }
        else if (!s.Contains("object TalkDSLDevInspector", StringComparison.Ordinal)
                 && !s.Contains("object DevInspector", StringComparison.Ordinal))
        {
            s = s.TrimEnd() + "\n\n" + AndroidDevInspectorStub;
        }

        // MainActivity may call ComposeView (Standalone). Ensure the MVU base declares it.
        if (!RegexContainsComposeViewOnBase(s))
            s = InjectAndroidComposeViewBase(s);

        if (s.Contains("fun ComposeView(model:", StringComparison.Ordinal)
            && !s.Contains("import androidx.compose.runtime.Composable", StringComparison.Ordinal))
        {
            s = System.Text.RegularExpressions.Regex.Replace(
                s,
                @"^(package\s+\S+)\n",
                "$1\n\nimport androidx.compose.runtime.Composable\n",
                System.Text.RegularExpressions.RegexOptions.Multiline);
        }

        return s;
    }

    private static bool RegexContainsComposeViewOnBase(string s)
        => System.Text.RegularExpressions.Regex.IsMatch(
            s,
            @"open class (TalkDSLMVUApp|MvuApp)[\s\S]*?fun ComposeView\(model:",
            System.Text.RegularExpressions.RegexOptions.Multiline);

    private static string InjectAndroidComposeViewBase(string source)
    {
        const string needle = "open fun usesComposeView(): Boolean = false";
        const string insert = """
    open fun usesComposeView(): Boolean = false
    @Composable
    open fun ComposeView(model: Any?, dispatch: Any?) {
    }
""";
        if (!source.Contains(needle, StringComparison.Ordinal))
            return source;
        // Avoid double-inject when Standalone already expanded the base.
        if (RegexContainsComposeViewOnBase(source))
            return source;
        return source.Replace(needle, insert.TrimEnd() + "\n", StringComparison.Ordinal);
    }

    private static string RegexReplace(string input, string pattern, string replacement)
        => System.Text.RegularExpressions.Regex.Replace(input, pattern, replacement,
            System.Text.RegularExpressions.RegexOptions.Multiline);

    private const string AndroidLauncherObject =
@"object TalkDSLLauncher {
    fun openUrl(urlObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        val ctx = TalkDSLAndroid.hostContext ?: return TalkDSLTask.rejected(""No Android host context"")
        return try {
            val intent = android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse(url))
                .addFlags(android.content.Intent.FLAG_ACTIVITY_NEW_TASK)
            ctx.startActivity(intent)
            TalkDSLTask.resolved(true)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }
}";

    private const string AndroidHttpObject =
@"object TalkDSLHttp {
    fun get(urlObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        return try {
            val fut = CompletableFuture.supplyAsync({
                val conn = (URL(url).openConnection() as HttpURLConnection).apply {
                    connectTimeout = 15_000
                    readTimeout = 15_000
                    requestMethod = ""GET""
                }
                val code = conn.responseCode
                if (code >= 400) throw TalkDSLTaskException(""HTTP $code ($url)"")
                conn.inputStream.bufferedReader().use { it.readText() } as Any?
            }, TalkDSLAsyncPools.workers)
            TalkDSLTask(fut)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }

    fun post(urlObj: Any?, headersObj: Any?, bodyObj: Any?): TalkDSLTask {
        val url = ssAsString(urlObj)
        val body = ssAsString(bodyObj)
        return try {
            val fut = CompletableFuture.supplyAsync({
                val conn = (URL(url).openConnection() as HttpURLConnection).apply {
                    connectTimeout = 15_000
                    readTimeout = 90_000
                    requestMethod = ""POST""
                    doOutput = true
                    setRequestProperty(""Content-Type"", ""application/json"")
                    if (headersObj is Map<*, *>) {
                        for ((k, v) in headersObj) {
                            val name = ssAsString(k)
                            if (!name.equals(""Content-Type"", ignoreCase = true)) {
                                setRequestProperty(name, ssAsString(v))
                            }
                        }
                    }
                }
                conn.outputStream.bufferedWriter().use { it.write(body) }
                val code = conn.responseCode
                val stream = if (code >= 400) conn.errorStream else conn.inputStream
                val text = stream?.bufferedReader()?.use { it.readText() } ?: """"
                if (code >= 400) throw TalkDSLTaskException(""HTTP $code $text"")
                text as Any?
            }, TalkDSLAsyncPools.workers)
            TalkDSLTask(fut)
        } catch (ex: Throwable) {
            TalkDSLTask.rejected(ex.message ?: ex.toString())
        }
    }
}";

    private const string AndroidDevInspectorStub =
@"object TalkDSLDevInspector {
    @Volatile var sceneJson: String? = null
    @Volatile var onScene: ((String?) -> Unit)? = null
    private var output: java.io.OutputStream? = null
    private val writeLock = Any()

    fun connect(hostIp: String = ""10.0.2.2"", port: Int = 5199) {
        Thread {
            try {
                val socket = java.net.Socket(hostIp, port)
                val out = socket.getOutputStream()
                output = out
                val req = ""GET /inspector/ HTTP/1.1\r\nHost: $hostIp:$port\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n""
                out.write(req.toByteArray(Charsets.UTF_8))
                out.flush()
                val input = socket.getInputStream()
                if (!consumeHttpHeaders(input)) return@Thread
                val hello = org.json.JSONObject()
                hello.put(""event"", ""hello"")
                sendDispatch(hello.toString())
                while (true) {
                    val text = readTextFrame(input) ?: break
                    if (text.isEmpty()) continue
                    if (text.contains(""\""command\"":\""release\"""")) {
                        sceneJson = null
                        android.os.Handler(android.os.Looper.getMainLooper()).post { onScene?.invoke(null) }
                    } else if (text.contains(""\""command\"":\""scene\"""")) {
                        sceneJson = text
                        android.os.Handler(android.os.Looper.getMainLooper()).post { onScene?.invoke(text) }
                    }
                }
            } catch (ex: Exception) {
                System.err.println(""TalkDSLDevInspector: connect failed ($hostIp:$port) — ${ex.message}"")
            }
        }.start()
    }

    fun halt(location: String, file: String, line: Int) {
        System.err.println(""TalkDSLDevInspector: halt at $location ($file:$line)"")
    }

    fun sendTransition(app: String, msg: String, modelSummary: String) {
    }

    fun sendDispatch(json: String) {
        val out = output ?: return
        synchronized(writeLock) {
            try {
                writeTextFrame(out, json)
            } catch (_: Exception) {
            }
        }
    }

    private fun consumeHttpHeaders(input: java.io.InputStream): Boolean {
        val untilBlank = StringBuilder()
        var last = 0
        while (true) {
            val b = input.read()
            if (b < 0) return false
            untilBlank.append(b.toChar())
            if (last == 10 && b == 10) return untilBlank.contains(""101"")
            if (last == 13 && b == 10 && untilBlank.endsWith(""\r\n\r\n"")) return untilBlank.contains(""101"")
            last = b
            if (untilBlank.length > 8192) return false
        }
    }

    private fun readTextFrame(input: java.io.InputStream): String? {
        val b0 = input.read()
        val b1 = input.read()
        if (b0 < 0 || b1 < 0) return null
        var len = b1 and 0x7F
        if (len == 126) {
            val hi = input.read()
            val lo = input.read()
            if (hi < 0 || lo < 0) return null
            len = (hi shl 8) or lo
        } else if (len == 127) {
            return null
        }
        if (len < 0 || len > 8_000_000) return null
        val data = ByteArray(len)
        var off = 0
        while (off < len) {
            val n = input.read(data, off, len - off)
            if (n < 0) return null
            off += n
        }
        val opcode = b0 and 0x0F
        if (opcode == 0x8) return null
        if (opcode != 0x1) return """"
        return String(data, Charsets.UTF_8)
    }

    private fun writeTextFrame(out: java.io.OutputStream, text: String) {
        val payload = text.toByteArray(Charsets.UTF_8)
        val mask = byteArrayOf(0x11, 0x22, 0x33, 0x44)
        out.write(0x81)
        if (payload.size < 126) {
            out.write(0x80 or payload.size)
        } else {
            out.write(0x80 or 126)
            out.write((payload.size shr 8) and 0xFF)
            out.write(payload.size and 0xFF)
        }
        out.write(mask)
        for (i in payload.indices) {
            out.write(payload[i].toInt() xor mask[i % 4].toInt())
        }
        out.flush()
    }
}
";

    private static string Sanitize(string name)
    {
        var sb = new StringBuilder();
        foreach (var ch in name.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
        }
        return sb.Length == 0 ? "app" : sb.ToString();
    }

    private static string EscapeXml(string s)
        => s.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string EmitSettings(string projectName) => $@"pluginManagement {{
    repositories {{
        google()
        mavenCentral()
        gradlePluginPortal()
    }}
}}
dependencyResolutionManagement {{
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {{
        google()
        mavenCentral()
    }}
}}
rootProject.name = ""{projectName}Android""
include("":app"")
";

    private static string EmitRootBuild() => @"plugins {
    id(""com.android.application"") version ""8.7.3"" apply false
    id(""org.jetbrains.kotlin.android"") version ""2.0.21"" apply false
    id(""org.jetbrains.kotlin.plugin.compose"") version ""2.0.21"" apply false
}
";

    private static string EmitAppBuild(string appId, string androidNamespace, bool viewModelHost = false)
    {
        var vmDeps = viewModelHost
            ? "    implementation(\"androidx.lifecycle:lifecycle-viewmodel-ktx:2.8.7\")\n"
            + "    implementation(\"androidx.lifecycle:lifecycle-viewmodel-compose:2.8.7\")\n"
            + "    implementation(\"androidx.lifecycle:lifecycle-runtime-compose:2.8.7\")\n"
            : "";
        return $@"plugins {{
    id(""com.android.application"")
    id(""org.jetbrains.kotlin.android"")
    id(""org.jetbrains.kotlin.plugin.compose"")
}}

android {{
    namespace = ""{androidNamespace}""
    compileSdk = 35

    defaultConfig {{
        applicationId = ""{appId}""
        minSdk = 26
        targetSdk = 35
        versionCode = 1
        versionName = ""1.0""
    }}

    buildTypes {{
        release {{
            isMinifyEnabled = false
            // Sample/dev deploy: sign release with the Android debug keystore so installRelease works.
            signingConfig = signingConfigs.getByName(""debug"")
        }}
    }}
    compileOptions {{
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }}
    kotlinOptions {{
        jvmTarget = ""17""
    }}
    buildFeatures {{
        compose = true
    }}
    androidResources {{
        // Keep underscore-prefixed web asset directories (e.g. Blazor WASM _framework/) in APK assets.
        ignoreAssetsPattern = ""!.svn:!.git:!.ds_store:!*.scc:.*:!CVS:!thumbs.db:!picasa.ini:!*~""
    }}
    packaging {{
        resources {{
            excludes += ""/META-INF/{{AL2.0,LGPL2.1}}""
        }}
    }}
}}

dependencies {{
    val composeBom = platform(""androidx.compose:compose-bom:2024.10.01"")
    implementation(composeBom)
    androidTestImplementation(composeBom)
    implementation(""androidx.compose.ui:ui"")
    implementation(""androidx.compose.ui:ui-tooling-preview"")
    implementation(""androidx.compose.material3:material3"")
    implementation(""androidx.activity:activity-compose:1.9.3"")
    implementation(""androidx.lifecycle:lifecycle-runtime-ktx:2.8.7"")
{vmDeps}    implementation(""com.google.android.gms:play-services-tasks:18.2.0"")
    implementation(""com.google.android.gms:play-services-basement:18.5.0"")
    implementation(fileTree(mapOf(""dir"" to ""libs"", ""include"" to listOf(""*.aar"", ""*.jar""))))
    debugImplementation(""androidx.compose.ui:ui-tooling"")
}}
";
    }

    private static string EmitManifest(string androidNamespace) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<manifest xmlns:android=""http://schemas.android.com/apk/res/android"">
    <uses-permission android:name=""android.permission.INTERNET"" />
    <application
        android:allowBackup=""true""
        android:label=""@string/app_name""
        android:supportsRtl=""true""
        android:usesCleartextTraffic=""true""
        android:theme=""@android:style/Theme.Material.Light.NoActionBar"">
        <activity
            android:name=""{androidNamespace}.MainActivity""
            android:exported=""true""
            android:configChanges=""orientation|screenSize|screenLayout|smallestScreenSize|keyboardHidden|uiMode|density""
            android:windowSoftInputMode=""adjustResize"">
            <intent-filter>
                <action android:name=""android.intent.action.MAIN"" />
                <category android:name=""android.intent.category.LAUNCHER"" />
            </intent-filter>
        </activity>
    </application>
</manifest>
";

    private static string EmitMainActivity(string entryClass, string projectName, bool viewModelHost = false)
    {
        var rootCall = viewModelHost
            ? $"TalkDSLIdiom.isPhone = LocalConfiguration.current.smallestScreenWidthDp < 600\n                {entryClass}Screen()"
            : $"TalkDSLRoot(entryApp = \"{entryClass}\")";
        var mainOnly = $@"package com.talkdsl.generated

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import android.content.Context

/** Host Application context for Platforms/Android Kotlin bridges. */
object TalkDSLAndroid {{
    @JvmField
    @Volatile
    var hostContext: Context? = null
}}

class MainActivity : ComponentActivity() {{
    override fun onCreate(savedInstanceState: Bundle?) {{
        super.onCreate(savedInstanceState)
        enableEdgeToEdge(
            statusBarStyle = SystemBarStyle.light(
                android.graphics.Color.TRANSPARENT,
                android.graphics.Color.TRANSPARENT
            ),
            navigationBarStyle = SystemBarStyle.light(
                android.graphics.Color.TRANSPARENT,
                android.graphics.Color.TRANSPARENT
            )
        )
        TalkDSLAndroid.hostContext = applicationContext
        try {{
            TalkDSLDevInspector.connect(hostIp = intent?.getStringExtra(""inspectorHost"") ?: ""10.0.2.2"")
        }} catch (_: Throwable) {{
        }}
        setContent {{
            MaterialTheme {{
                var liveScene by remember {{ mutableStateOf(TalkDSLDevInspector.sceneJson) }}
                DisposableEffect(Unit) {{
                    TalkDSLDevInspector.onScene = {{ json -> liveScene = json }}
                    onDispose {{ TalkDSLDevInspector.onScene = null }}
                }}
                val scene = liveScene
                if (scene != null) {{
                    TalkDSLLiveMirror(scene)
                }} else {{
                    {rootCall}
                }}
            }}
        }}
    }}
}}

@Composable
fun TalkDSLLiveMirror(message: String) {{
    val root = remember(message) {{
        try {{
            val obj = org.json.JSONObject(message)
            if (obj.has(""root"")) obj.getJSONObject(""root"") else obj
        }} catch (_: Exception) {{
            null
        }}
    }}
    if (root == null) {{
        Text(""Live scene could not be read"")
        return
    }}
    Column(Modifier.fillMaxSize().padding(12.dp)) {{
        TalkDSLLiveNode(root)
    }}
}}

@Composable
fun TalkDSLLiveNode(node: org.json.JSONObject) {{
    val kind = node.optString(""kind"")
    val children = node.optJSONArray(""children"")
    when (kind) {{
        ""HorizontalStack"" -> Row {{
            if (children != null) {{
                for (i in 0 until children.length()) TalkDSLLiveNode(children.getJSONObject(i))
            }}
        }}
        ""Button"", ""RaisedButton"" -> Button(onClick = {{
            val msg = node.optString(""onTap"")
            if (msg.isNotEmpty()) {{
                val payload = org.json.JSONObject()
                payload.put(""event"", ""dispatch"")
                payload.put(""msg"", msg)
                TalkDSLDevInspector.sendDispatch(payload.toString())
            }}
        }}) {{ Text(node.optString(""text"")) }}
        ""TextField"", ""SearchBar"" -> {{
            var value by remember(node.optString(""text"")) {{ mutableStateOf(node.optString(""text"")) }}
            OutlinedTextField(
                value = value,
                onValueChange = {{ next ->
                    value = next
                    val type = node.optString(""onChange"")
                    if (type.isNotEmpty()) {{
                        val payload = org.json.JSONObject()
                        payload.put(""event"", ""dispatch"")
                        payload.put(""type"", type)
                        payload.put(""value"", next)
                        TalkDSLDevInspector.sendDispatch(payload.toString())
                    }}
                }},
                label = {{ Text(node.optString(""placeholder"")) }},
                modifier = Modifier.fillMaxWidth()
            )
        }}
        ""Label"" -> Text(node.optString(""text""))
        ""ListView"" -> Column {{
            val items = node.optJSONArray(""items"")
            if (items != null) {{
                for (i in 0 until items.length()) {{
                    val item = items.optString(i)
                    Button(onClick = {{
                        val type = node.optString(""onSelect"")
                        if (type.isNotEmpty()) {{
                            val payload = org.json.JSONObject()
                            payload.put(""event"", ""dispatch"")
                            payload.put(""type"", type)
                            payload.put(""value"", item)
                            TalkDSLDevInspector.sendDispatch(payload.toString())
                        }}
                    }}) {{ Text(item) }}
                }}
            }}
        }}
        else -> Column {{
            if (children != null) {{
                for (i in 0 until children.length()) TalkDSLLiveNode(children.getJSONObject(i))
            }}
        }}
    }}
}}
";
        if (viewModelHost)
        {
            return mainOnly + """

@Composable
fun TalkDSLViewModelWidgetHost(
    tree: TalkDSLWidget?,
    onRefresh: () -> Unit
) {
    val mainHandler = remember { android.os.Handler(android.os.Looper.getMainLooper()) }

    DisposableEffect(Unit) {
        TalkDSLAnimateHook.handler = { key ->
            TalkDSLAnimationBus.request(key)
            mainHandler.post { TalkDSLAnimationBus.flush() }
        }
        TalkDSLSwipeHook.handler = { key, pos ->
            TalkDSLSwipeBus.request(key, pos)
            mainHandler.post { TalkDSLSwipeBus.flush() }
        }
        onDispose {
            TalkDSLAnimateHook.handler = null
            TalkDSLSwipeHook.handler = null
        }
    }

    LaunchedEffect(tree) {
        TalkDSLAnimationBus.flush()
        TalkDSLSwipeBus.flush()
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .windowInsetsPadding(WindowInsets.navigationBars)
    ) {
        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
        ) {
            if (tree != null) {
                CompositionLocalProvider(LocalTalkDSLStatusInset provides true) {
                    TalkDSLNavPageHost(tree) { onRefresh() }
                }
            }
        }
    }
}
""";
        }

        // MVU / widget host — append TalkDSLRoot (scrubbed to AppRoot in Standalone).
        return mainOnly + $@"

@Composable
fun TalkDSLRoot(entryApp: String) {{
    val idiomPhone = LocalConfiguration.current.smallestScreenWidthDp < 600
    TalkDSLIdiom.isPhone = idiomPhone
    val cfg = LocalConfiguration.current
    // HOST_PARITY: ScreenMetrics
    TalkDSLScreen.width = cfg.screenWidthDp
    TalkDSLScreen.height = cfg.screenHeightDp
    TalkDSLScreen.orientation = if (cfg.screenWidthDp >= cfg.screenHeightDp) ""landscape"" else ""portrait""
    TalkDSLScreen.sizeClass = if (cfg.screenWidthDp < 600) ""compact"" else if (cfg.screenWidthDp < 840) ""medium"" else ""expanded""
    TalkDSLScreen.platform = ""Android""
    val app = remember(idiomPhone) {{ ssCreateMvuApp(entryApp) }}
    if (app == null) {{
        Text(""No MVU app named '$entryApp'"")
        return
    }}
    val store = remember(idiomPhone) {{ TalkDSLMVUStore(app) }}
    var model by remember(idiomPhone) {{ mutableStateOf(store.model) }}
    var tree by remember(idiomPhone) {{ mutableStateOf(store.render()) }}
    val mainHandler = remember {{ android.os.Handler(android.os.Looper.getMainLooper()) }}

    fun refresh() {{
        model = store.model
        tree = store.render()
        TalkDSLAnimationBus.flush()
        TalkDSLSwipeBus.flush()
    }}

    // Cmd delay: / OfMsg / Task complete on worker threads — subscribe so Compose refreshes.
    // Cmd animate: queues animationKey targets; Cmd swipe:to: scrubs keyed horizontal carousels.
    DisposableEffect(store) {{
        TalkDSLAnimateHook.handler = {{ key -> TalkDSLAnimationBus.request(key) }}
        TalkDSLSwipeHook.handler = {{ key, pos ->
            TalkDSLSwipeBus.request(key, pos)
            mainHandler.post {{ TalkDSLSwipeBus.flush() }}
        }}
        val unsubscribe = store.subscribe {{ nextModel, nextTree ->
            mainHandler.post {{
                model = nextModel
                tree = nextTree ?: store.render()
                TalkDSLAnimationBus.flush()
                TalkDSLSwipeBus.flush()
            }}
        }}
        onDispose {{
            TalkDSLAnimateHook.handler = null
            TalkDSLSwipeHook.handler = null
            unsubscribe()
            store.dispose()
        }}
    }}

    // HOST_PARITY: ResponsiveStackResizePatch
    LaunchedEffect(cfg.screenWidthDp, cfg.screenHeightDp) {{
        tree = store.render()
    }}

    Column(
        modifier = Modifier
            .fillMaxSize()
            .windowInsetsPadding(WindowInsets.navigationBars)
    ) {{
        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
        ) {{
            if (app.usesComposeView()) {{
                CompositionLocalProvider(LocalTalkDSLStatusInset provides true) {{
                    app.ComposeView(model) {{ msg: Any? -> store.dispatch(msg) }}
                }}
            }} else {{
                val root = tree
                if (root != null) {{
                    CompositionLocalProvider(LocalTalkDSLStatusInset provides true) {{
                        TalkDSLNavPageHost(root) {{ refresh() }}
                    }}
                }}
            }}
        }}
        // Debug model strip omitted — keep MAUI-like chrome.
    }}
}}

";
    }

    private static string EmitAppFactory(IReadOnlyList<ClassNode> classes)
    {
        var mvuApps = classes
            .Where(c => c.Platform is not (TargetPlatform.iOS or TargetPlatform.macOS or TargetPlatform.Windows) && IsMvu(classes, c))
            .Select(c => c.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var sb = new StringBuilder();
        sb.AppendLine("package com.talkdsl.generated");
        sb.AppendLine();
        sb.AppendLine(mvuApps.Count == 0
            ? "val ssAndroidAvailableApps: List<String> = emptyList()"
            : $"val ssAndroidAvailableApps: List<String> = listOf({string.Join(", ", mvuApps.Select(a => $"\"{a}\""))})");
        sb.AppendLine();
        sb.AppendLine("fun ssCreateMvuApp(name: String): TalkDSLMVUApp? = when (name) {");
        foreach (var app in mvuApps)
            sb.AppendLine($"    \"{app}\" -> {app}()");
        sb.AppendLine("    else -> null");
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>Every Compose widget renderer, before unused ones are pruned for a particular app.</summary>
    public static string FullComposeWidgetsSource() => EmitComposeWidgets();

    private static string EmitComposeWidgets() => @"package com.talkdsl.generated

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.animation.core.Easing
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.tween
import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.foundation.gestures.Orientation
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.draggable
import androidx.compose.foundation.gestures.rememberDraggableState
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.wrapContentHeight
import androidx.compose.foundation.layout.wrapContentSize
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.wrapContentWidth
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.runtime.snapshotFlow
import kotlinx.coroutines.flow.distinctUntilChanged
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.CheckboxDefaults
import androidx.compose.material3.RadioButton
import androidx.compose.material3.RadioButtonDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.ui.graphics.PathFillType
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.rememberDrawerState
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.ScrollState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.zIndex
import androidx.compose.ui.graphics.TransformOrigin
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.layout.SubcomposeLayout
import androidx.compose.ui.layout.layout
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.IntOffset
import kotlin.math.roundToInt
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ColorFilter
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.res.painterResource
import androidx.compose.foundation.Image
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.platform.LocalLayoutDirection
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import androidx.compose.ui.graphics.asImageBitmap
import java.util.concurrent.ConcurrentHashMap
import kotlin.random.Random

/**
 * When true (Overlay layer with alignment:#center), stacks/buttons stay content-sized —
 * Live Avalonia must NOT stretch ribbons into a full-bleed banner.
 */
private val LocalTalkDSLOverlayCentered = compositionLocalOf { false }
private val LocalTalkDSLMeasureWrap = compositionLocalOf { false }
/** SwipeView rightItems: stretch to the row so the revealed Delete fills the card height. */
private val LocalTalkDSLSwipeAction = compositionLocalOf { false }
private val LocalTalkDSLGridCell = compositionLocalOf { false }
private val LocalTalkDSLStretchLabel = compositionLocalOf { false }
internal val LocalTalkDSLStatusInset = compositionLocalOf { false }
private val LocalTalkDSLRootNavHandled = compositionLocalOf { false }
private val LocalTalkDSLPageKey = compositionLocalOf { """" }
private val LocalTalkDSLOutgoingPage = compositionLocalOf { false }
/** Vertical ScrollView measures children with unbounded height. Star-row Grids wrap there. */
private val LocalTalkDSLUnboundedHeight = compositionLocalOf { false }

/** Preserves vertical ScrollView position per pageKey across MAUI NavigationPage push/pop transitions. */
private object TalkDSLScrollPositions {
    private val offsets = ConcurrentHashMap<String, Int>()
    fun get(key: String): Int = offsets[key] ?: 0
    fun put(key: String, value: Int) {
        if (key.isNotEmpty()) offsets[key] = value.coerceAtLeast(0)
    }
}

/**
 * Bridges `Cmd animate:` → Compose widgets with matching `animationKey:`.
 * request() may run off the UI thread; flush() bumps [tick] after the MVU tree posts.
 */
object TalkDSLAnimationBus {
    private val pending = ConcurrentHashMap.newKeySet<String>()
    private val versions = mutableStateMapOf<String, Int>()
    var tick by mutableIntStateOf(0)
        private set

    fun request(key: String) {
        if (key.isBlank()) return
        pending.add(key)
    }

    fun consume(key: String): Boolean = pending.remove(key)

    fun version(key: String): Int = versions[key] ?: 0

    fun flush() {
        if (pending.isEmpty()) return
        for (k in pending.toList()) {
            versions[k] = (versions[k] ?: 0) + 1
        }
        tick++
    }
}

/**
 * Bridges `Cmd swipe:to:` → horizontal carousel ScrollViews with matching `animationKey:`.
 * Mirrors Live TalkDSL's `WireCarouselPager` + `AnimateCarouselOffsetAsync`.
 */
object TalkDSLSwipeBus {
    data class SwipeRequest(val version: Int, val position: Int)

    private val pending = ConcurrentHashMap<String, Int>()
    private val requests = mutableStateMapOf<String, SwipeRequest>()
    private var seq = 0

    fun request(key: String, position: Int) {
        if (key.isBlank()) return
        pending[key] = position
    }

    fun latest(key: String): SwipeRequest? = requests[key]

    fun flush() {
        if (pending.isEmpty()) return
        for (k in pending.keys.toList()) {
            val pos = pending.remove(k) ?: continue
            seq++
            requests[k] = SwipeRequest(seq, pos)
        }
    }
}

/**
 * Survives MVU recompositions that remount AnimChrome (timer / play-again tree rebuilds).
 * Without this, scaleTo from:0 remounts at 0 and TOO BAD stays a speck forever.
 */
object TalkDSLAnimRetention {
    private val scale = ConcurrentHashMap<String, Float>()
    private val played = ConcurrentHashMap.newKeySet<String>()

    fun retainedScale(key: String, fallback: Float): Float = scale[key] ?: fallback

    fun putScale(key: String, value: Float) {
        scale[key] = value
    }

    fun markPlayed(key: String) {
        played.add(key)
    }

    fun wasPlayed(key: String): Boolean = played.contains(key)

    fun clear(key: String) {
        scale.remove(key)
        played.remove(key)
        TalkDSLAnimationBus.consume(key)
    }

    fun clearEndGame() {
        clear(""consolationRibbon"")
        clear(""congratsRibbon"")
        clear(""playAgainBtn"")
    }
}

private fun talkdslResolveAnimSpec(spec: Any?): Any? =
    if (spec == null) null else ssCallBlock(spec)

private fun talkdslAnimKind(spec: Any?): String =
    ssKeyString(ssAt(talkdslResolveAnimSpec(spec), ""kind"") ?: ""scalePulse"").trimStart('#').lowercase()

private fun talkdslAnimFloat(spec: Any?, name: String, default: Float): Float {
    val raw = ssAt(spec, name) ?: return default
    return ssDouble(raw).toFloat()
}

private fun talkdslAnimMs(spec: Any?): Int =
    maxOf(1, ssInt(ssAt(spec, ""ms"") ?: ssAt(spec, ""length"") ?: 100))

private fun talkdslAnimKids(spec: Any?): List<Any?> {
    val raw = ssAt(spec, ""anims"") ?: return emptyList()
    return ssCoerceList(raw)
}

/** MAUI / Live Penner BackOut (s=1.70158) — duration-based, not physics spring. */
private val TalkDSLSpringOutEasing = Easing { t ->
    val p = t - 1f
    1f + 2.70158f * p * p * p + 1.70158f * p * p
}

/** MAUI / Live Penner BackIn (s=1.70158). */
private val TalkDSLSpringInEasing = Easing { t ->
    t * t * (2.70158f * t - 1.70158f)
}

private fun talkdslAnimEasing(spec: Any?): Easing {
    val name = ssKeyString(ssAt(spec, ""easing"") ?: ""Linear"").trimStart('#').lowercase()
    return when {
        name.contains(""springout"") || name == ""spring"" -> TalkDSLSpringOutEasing
        name.contains(""springin"") -> TalkDSLSpringInEasing
        name.contains(""cubicout"") || name == ""cubic"" -> CubicBezierEasing(0.33f, 1f, 0.68f, 1f)
        name.contains(""cubicin"") -> CubicBezierEasing(0.32f, 0f, 0.67f, 0f)
        name.contains(""sinout"") || name.contains(""sineout"") -> CubicBezierEasing(0.39f, 0.575f, 0.565f, 1f)
        name.contains(""linear"") -> LinearEasing
        else -> FastOutSlowInEasing
    }
}

private fun talkdslAnimInitialScale(spec: Any?): Float {
    if (spec == null) return 1f
    when (talkdslAnimKind(spec)) {
        ""scaleto"" -> return talkdslAnimFloat(spec, ""from"", 1f)
        ""parallel"", ""sequence"" -> {
            for (kid in talkdslAnimKids(spec)) {
                if (talkdslAnimKind(kid) == ""scaleto"")
                    return talkdslAnimFloat(kid, ""from"", 1f)
            }
        }
    }
    return 1f
}

private fun talkdslAnimTargetScale(spec: Any?): Float {
    if (spec == null) return 1f
    when (talkdslAnimKind(spec)) {
        ""scaleto"" -> return talkdslAnimFloat(spec, ""to"", 1f)
        ""parallel"", ""sequence"" -> {
            for (kid in talkdslAnimKids(spec)) {
                if (talkdslAnimKind(kid) == ""scaleto"")
                    return talkdslAnimFloat(kid, ""to"", 1f)
            }
        }
    }
    return 1f
}

private fun talkdslAnimInitialRotation(spec: Any?): Float {
    if (spec == null) return 0f
    when (talkdslAnimKind(spec)) {
        ""rotateto"" -> return talkdslAnimFloat(spec, ""from"", 0f)
        ""parallel"", ""sequence"" -> {
            for (kid in talkdslAnimKids(spec)) {
                if (talkdslAnimKind(kid) == ""rotateto"")
                    return talkdslAnimFloat(kid, ""from"", 0f)
            }
        }
    }
    return 0f
}

private fun talkdslAnimInitialAlpha(spec: Any?): Float {
    if (spec == null) return 1f
    when (talkdslAnimKind(spec)) {
        ""fadeto"" -> return talkdslAnimFloat(spec, ""from"", 1f)
        ""parallel"", ""sequence"" -> {
            for (kid in talkdslAnimKids(spec)) {
                if (talkdslAnimKind(kid) == ""fadeto"")
                    return talkdslAnimFloat(kid, ""from"", 1f)
            }
        }
    }
    return 1f
}

private suspend fun talkdslAnimTo(
    anim: Animatable<Float, *>,
    target: Float,
    spec: Any?
) {
    // Always duration-based (Live / MAUI). SpringOut is Penner BackOver ms — not physics spring.
    val ms = talkdslAnimMs(spec)
    anim.animateTo(target, tween(durationMillis = ms, easing = talkdslAnimEasing(spec)))
}

private suspend fun talkdslPlayAnim(
    specIn: Any?,
    scale: Animatable<Float, *>,
    rotation: Animatable<Float, *>,
    alpha: Animatable<Float, *>,
    offsetX: Animatable<Float, *>,
    pageWidthPx: Float,
    scaleToOverride: Float? = null
) {
    val spec = talkdslResolveAnimSpec(specIn) ?: return
    when (talkdslAnimKind(spec)) {
        ""scalepulse"" -> {
            val to = talkdslAnimFloat(spec, ""to"", 1.2f)
            talkdslAnimTo(scale, to, spec)
            talkdslAnimTo(scale, 1f, spec)
        }
        ""scaleto"" -> {
            val from = talkdslAnimFloat(spec, ""from"", scale.value)
            val to = scaleToOverride ?: talkdslAnimFloat(spec, ""to"", 1f)
            scale.snapTo(from)
            talkdslAnimTo(scale, to, spec)
        }
        ""fadepulse"" -> {
            val to = talkdslAnimFloat(spec, ""to"", 0.2f)
            val original = alpha.value
            talkdslAnimTo(alpha, to, spec)
            talkdslAnimTo(alpha, original, spec)
        }
        ""fadeto"" -> {
            val from = talkdslAnimFloat(spec, ""from"", alpha.value)
            val to = talkdslAnimFloat(spec, ""to"", 1f)
            alpha.snapTo(from)
            talkdslAnimTo(alpha, to, spec)
        }
        ""rotateto"" -> {
            val from = talkdslAnimFloat(spec, ""from"", rotation.value)
            val to = talkdslAnimFloat(spec, ""to"", 0f)
            rotation.snapTo(from)
            talkdslAnimTo(rotation, to, spec)
        }
        // MAUI NavigationPage PushAsync — translate only (same as Live / Flyout chrome; no alpha fade).
        ""slideinfromright"" -> {
            val width = if (pageWidthPx > 1f) pageWidthPx else talkdslAnimFloat(spec, ""to"", 400f)
            alpha.snapTo(1f)
            offsetX.snapTo(width)
            talkdslAnimTo(offsetX, 0f, spec)
            offsetX.snapTo(0f)
        }
        // MAUI NavigationPage PopAsync — revealed page settles from the leading edge.
        ""slideinfromleft"" -> {
            val width = if (pageWidthPx > 1f) pageWidthPx else talkdslAnimFloat(spec, ""to"", 400f)
            val from = -kotlin.math.abs(width) * 0.3f
            alpha.snapTo(1f)
            offsetX.snapTo(from)
            talkdslAnimTo(offsetX, 0f, spec)
            offsetX.snapTo(0f)
        }
        ""parallel"" -> {
            coroutineScope {
                for (kid in talkdslAnimKids(spec)) {
                    launch { talkdslPlayAnim(kid, scale, rotation, alpha, offsetX, pageWidthPx, scaleToOverride) }
                }
            }
        }
        ""sequence"" -> {
            for (kid in talkdslAnimKids(spec)) {
                talkdslPlayAnim(kid, scale, rotation, alpha, offsetX, pageWidthPx, scaleToOverride)
            }
        }
        ""vibrate"", ""shake"" -> {
            val ms = talkdslAnimMs(spec)
            val started = android.os.SystemClock.uptimeMillis()
            while (true) {
                val t = ((android.os.SystemClock.uptimeMillis() - started).toFloat() / ms).coerceIn(0f, 1f)
                if (t >= 1f) break
                val decay = 1f - t
                val wave = kotlin.math.sin(t * 18f * Math.PI.toFloat() * 2f)
                offsetX.snapTo(wave * 18f * decay)
                rotation.snapTo(wave * 6f * decay)
                kotlinx.coroutines.delay(16)
            }
            offsetX.snapTo(0f)
            rotation.snapTo(0f)
        }
        else -> {
            // Unknown kind: gentle scale pulse so chrome still reacts.
            talkdslAnimTo(scale, 1.15f, spec)
            talkdslAnimTo(scale, 1f, spec)
        }
    }
}

@Composable
fun TalkDSLAnimChrome(animKey: String, animSpec: Any?, content: @Composable () -> Unit) {
    val overlayCentered = LocalTalkDSLOverlayCentered.current
    val specTo = talkdslAnimTargetScale(animSpec)
    val fromScale = talkdslAnimInitialScale(animSpec)
    var parentW by remember(animKey) { mutableStateOf(0) }
    var contentW by remember(animKey) { mutableStateOf(0) }
    // MAUI: maxScale = (0.9 * board.Width / ribbonWidth) or (board.Width / playAgainWidth).
    val fitTo = if (overlayCentered && parentW > 0 && contentW > 0) {
        val factor = if (animKey.contains(""play"", ignoreCase = true)) 1f else 0.9f
        factor * parentW.toFloat() / contentW.toFloat()
    } else 0f
    val targetScale = maxOf(specTo, fitTo, 1f)
    // NEVER default to scale 0 after a completed enter — Play again must stay readable if
    // Cmd animate: is lost. Pending enter-from-zero stays at fromScale (invisible) until playOnce.
    val resting = TalkDSLAnimRetention.retainedScale(animKey, targetScale)
    val alreadyDone = TalkDSLAnimRetention.wasPlayed(animKey)
    val scale = remember(animKey) {
        Animatable(
            when {
                alreadyDone -> resting
                fromScale < 0.05f -> fromScale
                else -> maxOf(specTo, 1f)
            }
        )
    }
    val rotation = remember(animKey) { Animatable(if (alreadyDone) 0f else talkdslAnimInitialRotation(animSpec)) }
    val alpha = remember(animKey) { Animatable(1f) }
    val offsetX = remember(animKey) { Animatable(0f) }
    val keyVersion = TalkDSLAnimationBus.version(animKey)
    val fallbackScreenW = with(LocalDensity.current) { LocalConfiguration.current.screenWidthDp.dp.toPx() }
    var started by remember(animKey) { mutableStateOf(alreadyDone) }
    var finished by remember(animKey) { mutableStateOf(alreadyDone) }
    val measured = !overlayCentered || (parentW > 0 && contentW > 0)

    suspend fun playOnce(to: Float, force: Boolean = false) {
        if (started && !force) return
        started = true
        finished = false
        TalkDSLAnimRetention.markPlayed(animKey)
        try {
            scale.snapTo(fromScale)
            rotation.snapTo(talkdslAnimInitialRotation(animSpec))
            talkdslPlayAnim(
                animSpec, scale, rotation, alpha, offsetX,
                pageWidthPx = maxOf(parentW.toFloat(), contentW.toFloat(), fallbackScreenW),
                scaleToOverride = to)
            val end = maxOf(scale.value, to, 1f)
            scale.snapTo(end)
            offsetX.snapTo(0f)
            TalkDSLAnimRetention.putScale(animKey, end)
            finished = true
        } catch (ex: kotlinx.coroutines.CancellationException) {
            // Fit-measure / tick restarted this effect after snapTo(width/0) — must use NonCancellable
            // because suspend snapTo() on an already-cancelled coroutine throws before offsetX resets to 0.
            withContext(NonCancellable) {
                val end = maxOf(to, 1f)
                scale.snapTo(end)
                rotation.snapTo(0f)
                offsetX.snapTo(0f)
                alpha.snapTo(1f)
                TalkDSLAnimRetention.putScale(animKey, end)
                finished = true
            }
            throw ex
        }
    }

    // Do NOT key on targetScale — that cancelled enter anims mid-flight (Play again stuck at 0).
    // Do NOT key on animSpec — navAnimFor builds a fresh dict each view; that cancelled slides.
    // Key on per-key version so unrelated Cmd animate: flushes never cancel this chrome.
    LaunchedEffect(animKey, keyVersion, measured) {
        if (!measured) return@LaunchedEffect
        val busHit = TalkDSLAnimationBus.consume(animKey)
        if (busHit) {
            playOnce(targetScale, force = true)
            return@LaunchedEffect
        }
        if (started) return@LaunchedEffect
        if (fromScale < 0.05f) playOnce(targetScale)
    }
    // Late MAUI fit only AFTER enter completes — never snap mid Linear/SpringOut
    // (was jumping TOO BAD from speck → full board as soon as scale crossed 1).
    LaunchedEffect(animKey, targetScale, measured, finished) {
        if (!measured || !finished || targetScale <= 1.01f) return@LaunchedEffect
        if (targetScale > scale.value + 0.05f) {
            scale.snapTo(targetScale)
            TalkDSLAnimRetention.putScale(animKey, targetScale)
        }
    }

    // Overlay ribbons stay wrapContentSize. Page / ScrollView chrome (NavigationPage slide)
    // must fillMaxSize — wrapContentSize collapses the body to empty under the nav bar.
    val sizeMod = if (overlayCentered) Modifier.wrapContentSize() else Modifier.fillMaxSize()
    Box(
        modifier = sizeMod
            .onGloballyPositioned { coords ->
                val pw = coords.parentLayoutCoordinates?.size?.width ?: 0
                if (pw > 0) parentW = pw
            }
            .onSizeChanged { contentW = it.width }
            .offset { IntOffset(offsetX.value.roundToInt(), 0) }
            .graphicsLayer {
                scaleX = scale.value
                scaleY = scale.value
                rotationZ = rotation.value
                this.alpha = alpha.value
                clip = false
                transformOrigin = TransformOrigin.Center
            },
        contentAlignment = if (overlayCentered) Alignment.Center else Alignment.TopStart
    ) {
        content()
    }
}

private fun findNavPageSlideSpec(node: TalkDSLWidget, depth: Int = 0): Pair<String, Any?>? {
    if (depth > 4) return null
    val animKey = node.prop(""animationKey"")?.let { ssKeyString(it) }
    if (animKey == ""navPage"") {
        val spec = node.prop(""animate"")
        if (spec != null) {
            val kind = talkdslAnimKind(spec)
            if (kind == ""slideinfromright"" || kind == ""slideinfromleft"") {
                return kind to spec
            }
        }
        return """" to null
    }
    for (child in node.children) {
        val found = findNavPageSlideSpec(child, depth + 1)
        if (found != null) return found
    }
    return null
}

/**
 * MAUI NavigationPage two-page slide transition host (PushAsync / PopAsync).
 * Keeps the previous page rendered underneath with -30% parallax + dimming scrim
 * while the pushed page (navBar + body) slides in from +100% → 0% (or departing page
 * slides out 0% → +100% on pop), using GPU graphicsLayer without remounting the active page.
 */
@Composable
fun TalkDSLNavPageHost(root: TalkDSLWidget, onChanged: () -> Unit) {
    val pageKey = root.prop(""pageKey"")?.let { ssKeyString(it) } ?: """"
    val navSlide = findNavPageSlideSpec(root)
    val rootHandlesNav = pageKey.isNotEmpty() && navSlide != null

    var activeKey by remember { mutableStateOf(pageKey) }
    var activeTree by remember { mutableStateOf(root) }
    var outgoingKey by remember { mutableStateOf("""") }
    var outgoingTree by remember { mutableStateOf<TalkDSLWidget?>(null) }
    var transitionDir by remember { mutableIntStateOf(0) } // +1 push, -1 pop, 0 idle
    var transitionId by remember { mutableIntStateOf(0) }
    var animatedId by remember { mutableIntStateOf(0) }
    var transitionMs by remember { mutableIntStateOf(320) }
    var transitionEasing by remember { mutableStateOf<Easing>(CubicBezierEasing(0.33f, 1f, 0.68f, 1f)) }
    val progress = remember { Animatable(1f) }
    var hostWidthPx by remember { mutableFloatStateOf(0f) }

    if (pageKey != activeKey) {
        val prevKey = activeKey
        val prevTree = activeTree
        activeKey = pageKey
        activeTree = root
        val kind = navSlide?.first ?: """"
        if (pageKey.isNotEmpty() && prevKey.isNotEmpty() && (kind == ""slideinfromright"" || kind == ""slideinfromleft"")) {
            outgoingKey = prevKey
            outgoingTree = prevTree
            transitionDir = if (kind == ""slideinfromright"") 1 else -1
            transitionMs = talkdslAnimMs(navSlide?.second)
            transitionEasing = talkdslAnimEasing(navSlide?.second)
            transitionId++
            TalkDSLAnimationBus.consume(""navPage"")
        } else {
            outgoingKey = """"
            outgoingTree = null
            transitionDir = 0
        }
    } else {
        activeTree = root
        if (rootHandlesNav) TalkDSLAnimationBus.consume(""navPage"")
    }

    LaunchedEffect(transitionId) {
        if (transitionId == 0 || transitionDir == 0) return@LaunchedEffect
        progress.snapTo(0f)
        animatedId = transitionId
        try {
            progress.animateTo(
                targetValue = 1f,
                animationSpec = tween(durationMillis = transitionMs, easing = transitionEasing)
            )
        } finally {
            withContext(NonCancellable) {
                progress.snapTo(1f)
                outgoingKey = """"
                outgoingTree = null
                transitionDir = 0
            }
        }
    }

    val fallbackW = with(LocalDensity.current) { LocalConfiguration.current.screenWidthDp.dp.toPx() }
    val widthPx = if (hostWidthPx > 1f) hostWidthPx else fallbackW
    val p = if (transitionDir != 0) {
        if (animatedId == transitionId) progress.value else 0f
    } else 1f
    val out = outgoingTree
    val isPushing = out != null && transitionDir == 1
    val isPopping = out != null && transitionDir == -1

    Box(
        modifier = Modifier
            .fillMaxSize()
            .clipToBounds()
            .onSizeChanged { if (it.width > 0) hostWidthPx = it.width.toFloat() }
    ) {
        CompositionLocalProvider(LocalTalkDSLRootNavHandled provides rootHandlesNav) {
            // Slot A: active page — always in the same slot so finishing push/pop never remounts it.
            val activeBg = if (isPushing) (parseComposeColor(activeTree.colorProp(""backgroundColor"")) ?: Color.White) else Color.Transparent
            val activeTx = when {
                isPushing -> widthPx * (1f - p)
                isPopping -> -0.30f * widthPx * (1f - p)
                else -> 0f
            }
            val activeZ = if (isPopping) 0f else 1f
            val activeShadow = if (isPushing && p < 0.99f) 24f else 0f
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .zIndex(activeZ)
                    .graphicsLayer {
                        translationX = activeTx
                        shadowElevation = activeShadow
                    }
                    .then(if (activeBg != Color.Transparent) Modifier.background(activeBg) else Modifier)
            ) {
                key(activeKey) {
                    CompositionLocalProvider(
                        LocalTalkDSLPageKey provides activeKey,
                        LocalTalkDSLOutgoingPage provides false
                    ) {
                        RenderWidget(activeTree, onChanged)
                    }
                }
                if (isPopping) {
                    val scrimAlpha = (0.14f * (1f - p)).coerceIn(0f, 0.14f)
                    Box(
                        modifier = Modifier
                            .fillMaxSize()
                            .background(Color.Black.copy(alpha = scrimAlpha))
                    )
                }
            }

            // Slot B: outgoing page — stays visible underneath on push or slides off to the right on pop.
            if (out != null && (isPushing || isPopping)) {
                val outBg = if (isPopping) (parseComposeColor(out.colorProp(""backgroundColor"")) ?: Color.White) else Color.Transparent
                val outTx = if (isPushing) -0.30f * widthPx * p else widthPx * p
                val outZ = if (isPopping) 1f else 0f
                val outShadow = if (isPopping && p < 0.99f) 24f else 0f
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .zIndex(outZ)
                        .graphicsLayer {
                            translationX = outTx
                            shadowElevation = outShadow
                        }
                        .then(if (outBg != Color.Transparent) Modifier.background(outBg) else Modifier)
                ) {
                    key(outgoingKey) {
                        CompositionLocalProvider(
                            LocalTalkDSLPageKey provides outgoingKey,
                            LocalTalkDSLOutgoingPage provides true
                        ) {
                            RenderWidget(out) {}
                        }
                    }
                    if (isPushing) {
                        val scrimAlpha = (0.14f * p).coerceIn(0f, 0.14f)
                        Box(
                            modifier = Modifier
                                .fillMaxSize()
                                .background(Color.Black.copy(alpha = scrimAlpha))
                        )
                    }
                }
            }
        }
    }
}

@Composable
fun RenderWidget(node: TalkDSLWidget, onChanged: () -> Unit) {
    // HOST_PARITY: PageFlowDirection — MAUI FlowDirection RightToLeft mirrors the page.
    val flow = node.stringProp(""flowDirection"", """").trimStart('#')
    if (flow.equals(""rtl"", ignoreCase = true) || flow.equals(""rightToLeft"", ignoreCase = true)) {
        CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
            RenderWidgetFlow(node, onChanged)
        }
        return
    }
    RenderWidgetFlow(node, onChanged)
}

@Composable
private fun RenderWidgetFlow(node: TalkDSLWidget, onChanged: () -> Unit) {
    val vis = node.prop(""visible"")
    if (vis != null && !ssBool(vis)) return
    val animKeyRaw = node.prop(""animationKey"")
    val animSpec = node.prop(""animate"")
    val animKey = animKeyRaw?.let { ssKeyString(it) }
    val handledByRootNav = LocalTalkDSLRootNavHandled.current && animKey == ""navPage""
    // HOST_PARITY: WidgetRotationScale — MAUI Rotation/Scale. Image keeps its own rotate.
    val widgetRot = if (node.kind == ""Image"" || node.kind == ""ImageButton"") 0.0 else node.doubleProp(""rotation"", 0.0)
    val widgetScale = if (node.kind == ""Image"" || node.kind == ""ImageButton"" || node.prop(""scale"") == null) 1.0 else node.doubleProp(""scale"", 1.0)
    val transformChrome = animKey == null && (widgetRot != 0.0 || widgetScale != 1.0)
    if (animKey != null && animSpec != null && !handledByRootNav) {
        TalkDSLAnimChrome(animKey, animSpec) {
            RenderWidgetBody(node, onChanged)
        }
    } else if (transformChrome) {
        Box(Modifier.graphicsLayer {
            rotationZ = widgetRot.toFloat()
            scaleX = widgetScale.toFloat()
            scaleY = widgetScale.toFloat()
        }) {
            RenderWidgetBody(node, onChanged)
        }
    } else {
        RenderWidgetBody(node, onChanged)
    }
}

// HOST_PARITY: GridCellDescendants — LocalTalkDSLGridCell sizes the direct Grid child.
// Nested Labels must wrap, or a title Label fillMaxSize hides the description under it.
@Composable
private fun RenderGridCellDescendant(node: TalkDSLWidget, onChanged: () -> Unit) {
    CompositionLocalProvider(LocalTalkDSLGridCell provides false) {
        RenderWidget(node, onChanged)
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun RenderWidgetBody(node: TalkDSLWidget, onChanged: () -> Unit) {
    // Parity with Live: userAppTheme: drives AppThemeBinding Light/Dark resolution in ssColor.
    node.prop(""userAppTheme"")?.let { theme ->
        TalkDSLTheme.isDark = ssKeyString(theme).trimStart('#').equals(""dark"", ignoreCase = true)
    }
    when (node.kind) {
        ""RefreshView"" -> {
            // HOST_PARITY: RefreshViewPointerPull — gesture pull only (not fling-as-refresh).
            val refreshing = node.boolProp(""isRefreshing"")
            val onRefresh = node.prop(""onRefresh"") ?: node.prop(""onTap"")
            PullToRefreshBox(
                isRefreshing = refreshing,
                onRefresh = {
                    if (onRefresh != null) {
                        ssCallBlock(onRefresh)
                        onChanged()
                    }
                },
                modifier = Modifier.fillMaxWidth().fillMaxHeight()
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        ""SwipeView"" -> {
            // HOST_PARITY: SwipeViewReveal — swipe left to reveal rightItems: (not always-visible Delete).
            // Offset is pixels. The action width is dp (Button width: 88). Clamping to a raw 88f
            // stops the row after ~23dp on a phone, so Delete stays covered.
            // draggable(Horizontal) keeps a vertical ScrollView from taking the rest of the gesture.
            val actions = node.prop(""rightItems"") as? TalkDSLWidget
            val declaredW = (actions?.doubleProp(""width"", 88.0) ?: 88.0).toFloat().coerceAtLeast(1f)
            val actionPx = with(LocalDensity.current) { declaredW.dp.toPx() }
            var offsetX by remember { mutableFloatStateOf(0f) }
            val dragState = rememberDraggableState { delta ->
                offsetX = (offsetX + delta).coerceIn(-actionPx, 0f)
            }
            Box(modifier = Modifier.fillMaxWidth().clipToBounds()) {
                if (actions != null && offsetX < -0.5f) {
                    Box(Modifier.matchParentSize()) {
                        Box(
                            Modifier
                                .align(Alignment.CenterEnd)
                                .width(declaredW.dp)
                                .fillMaxHeight()
                        ) {
                            CompositionLocalProvider(LocalTalkDSLSwipeAction provides true) {
                                RenderWidget(actions, onChanged)
                            }
                        }
                    }
                }
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .offset { IntOffset(offsetX.roundToInt(), 0) }
                        .draggable(
                            state = dragState,
                            orientation = Orientation.Horizontal,
                            onDragStopped = { velocity ->
                                val flungOpen = velocity < -800f
                                val flungShut = velocity > 800f
                                offsetX = when {
                                    flungShut -> 0f
                                    flungOpen || offsetX <= -actionPx * 0.45f -> -actionPx
                                    else -> 0f
                                }
                            }
                        )
                ) {
                    node.children.forEach { child -> RenderWidget(child, onChanged) }
                }
            }
        }
        ""Ellipse"" -> {
            // HOST_PARITY: EllipseShape — MAUI Ellipse fill:/stroke: (true oval, not rounded Card).
            val ew = node.doubleProp(""width"", 100.0).dp
            val eh = node.doubleProp(""height"", 100.0).dp
            val fill = parseComposeColor(node.colorProp(""fill"") ?: node.colorProp(""backgroundColor""))
            val stroke = parseComposeColor(node.colorProp(""stroke"") ?: node.colorProp(""borderColor""))
            var thick = node.doubleProp(""strokeThickness"", node.doubleProp(""borderThickness"", 0.0))
            if (stroke != null && thick <= 0.0) thick = 4.0
            Canvas(modifier = Modifier.width(ew).height(eh).then(node.marginMod())) {
                val inset = (thick.dp.toPx() / 2f)
                if (fill != null) {
                    drawOval(color = fill, topLeft = Offset(inset, inset), size = Size(size.width - inset * 2, size.height - inset * 2))
                }
                if (stroke != null && thick > 0.0) {
                    drawOval(
                        color = stroke,
                        topLeft = Offset(inset, inset),
                        size = Size(size.width - inset * 2, size.height - inset * 2),
                        style = Stroke(width = thick.dp.toPx())
                    )
                }
            }
        }
        ""Line"" -> {
            // HOST_PARITY: LineShape — MAUI Shapes Line (x1/y1/x2/y2 + stroke).
            val x1 = node.doubleProp(""x1"", 0.0)
            val y1 = node.doubleProp(""y1"", 0.0)
            val x2 = node.doubleProp(""x2"", 0.0)
            val y2 = node.doubleProp(""y2"", 0.0)
            val stroke = parseComposeColor(node.colorProp(""stroke"") ?: node.colorProp(""strokeColor"")) ?: Color(0xFFF43F5E)
            var thick = node.doubleProp(""strokeThickness"", 4.0)
            if (thick <= 0.0) thick = 4.0
            val minX = minOf(x1, x2)
            val minY = minOf(y1, y2)
            val maxX = maxOf(x1, x2)
            val maxY = maxOf(y1, y2)
            val pad = thick
            val lw = maxOf(thick * 2, maxX - minX + pad * 2).dp
            val lh = maxOf(thick * 2, maxY - minY + pad * 2).dp
            val cap = when (ssKeyString(node.prop(""strokeLineCap"") ?: ""round"").trimStart('#').lowercase()) {
                ""flat"", ""butt"" -> StrokeCap.Butt
                ""square"" -> StrokeCap.Square
                else -> StrokeCap.Round
            }
            Canvas(modifier = Modifier.width(lw).height(lh)) {
                val p = pad.dp.toPx()
                drawLine(
                    color = stroke,
                    start = Offset(((x1 - minX).dp.toPx() + p).toFloat(), ((y1 - minY).dp.toPx() + p).toFloat()),
                    end = Offset(((x2 - minX).dp.toPx() + p).toFloat(), ((y2 - minY).dp.toPx() + p).toFloat()),
                    strokeWidth = thick.dp.toPx(),
                    cap = cap
                )
            }
        }
        ""Polygon"" -> {
            // HOST_PARITY: PolygonShape — MAUI Shapes Polygon (points + fill/stroke).
            val ptsRaw = ssKeyString(node.prop(""points"") ?: """")
            val nums = ptsRaw.replace(',', ' ').trim().split(Regex(""\\s+"")).mapNotNull { it.toDoubleOrNull() }
            val coords = mutableListOf<Pair<Double, Double>>()
            var i = 0
            while (i + 1 < nums.size) {
                coords.add(Pair(nums[i], nums[i + 1]))
                i += 2
            }
            val fill = parseComposeColor(node.colorProp(""fill"") ?: node.colorProp(""backgroundColor"")) ?: Color(0xFF7C5CFF)
            val stroke = parseComposeColor(node.colorProp(""stroke"") ?: node.colorProp(""borderColor""))
            var thick = node.doubleProp(""strokeThickness"", 0.0)
            if (stroke != null && thick <= 0.0) thick = 3.0
            if (coords.size < 3) {
                Box(modifier = Modifier.size(48.dp).background(fill)) {}
            } else {
                val minX = coords.minOf { it.first }
                val minY = coords.minOf { it.second }
                val maxX = coords.maxOf { it.first }
                val maxY = coords.maxOf { it.second }
                val pad = maxOf(thick, 1.0)
                val pw = maxOf(pad * 2, maxX - minX + pad * 2).dp
                val ph = maxOf(pad * 2, maxY - minY + pad * 2).dp
                Canvas(modifier = Modifier.width(pw).height(ph)) {
                    val p = pad.dp.toPx()
                    val path = Path().apply {
                        val rule = ssKeyString(node.prop(""fillRule"") ?: ""evenodd"").trimStart('#').lowercase()
                        fillType = if (rule == ""nonzero"") PathFillType.NonZero else PathFillType.EvenOdd
                    }
                    val first = coords[0]
                    path.moveTo(((first.first - minX).dp.toPx() + p).toFloat(), ((first.second - minY).dp.toPx() + p).toFloat())
                    for (idx in 1 until coords.size) {
                        val c = coords[idx]
                        path.lineTo(((c.first - minX).dp.toPx() + p).toFloat(), ((c.second - minY).dp.toPx() + p).toFloat())
                    }
                    path.close()
                    drawPath(path = path, color = fill)
                    if (stroke != null && thick > 0.0) {
                        drawPath(path = path, color = stroke, style = Stroke(width = thick.dp.toPx()))
                    }
                }
            }
        }
        ""Polyline"" -> {
            // HOST_PARITY: PolylineShape — MAUI Shapes Polyline (points + stroke, Aspect).
            val ptsRaw = ssKeyString(node.prop(""points"") ?: """")
            val nums = ptsRaw.replace(',', ' ').trim().split(Regex(""\\s+"")).mapNotNull { it.toDoubleOrNull() }
            val coords = mutableListOf<Pair<Double, Double>>()
            var i = 0
            while (i + 1 < nums.size) {
                coords.add(Pair(nums[i], nums[i + 1]))
                i += 2
            }
            val stroke = parseComposeColor(node.colorProp(""stroke"") ?: node.colorProp(""borderColor"")) ?: Color(0xFFF43F5E)
            var thick = node.doubleProp(""strokeThickness"", 3.0)
            if (thick <= 0.0) thick = 3.0
            val join = when (ssKeyString(node.prop(""strokeLineJoin"") ?: ""round"").trimStart('#').lowercase()) {
                ""bevel"" -> StrokeJoin.Bevel
                ""miter"" -> StrokeJoin.Miter
                else -> StrokeJoin.Round
            }
            val aspect = ssKeyString(node.prop(""aspect"") ?: ""uniform"").trimStart('#').lowercase()
            val boxW = node.doubleProp(""width"", 260.0).dp
            val boxH = node.doubleProp(""height"", 160.0).dp
            if (coords.size < 2) {
                Box(modifier = Modifier.width(boxW).height(boxH)) {}
            } else {
                val minX = coords.minOf { it.first }
                val minY = coords.minOf { it.second }
                val maxX = coords.maxOf { it.first }
                val maxY = coords.maxOf { it.second }
                val spanX = maxOf(maxX - minX, 0.001)
                val spanY = maxOf(maxY - minY, 0.001)
                Canvas(modifier = Modifier.width(boxW).height(boxH)) {
                    val pad = thick.dp.toPx()
                    val availW = (size.width - pad * 2).coerceAtLeast(1f)
                    val availH = (size.height - pad * 2).coerceAtLeast(1f)
                    val sx = availW / spanX.toFloat()
                    val sy = availH / spanY.toFloat()
                    val scale = when (aspect) {
                        ""fill"" -> 1f // use sx/sy independently below
                        ""none"" -> 1f
                        else -> minOf(sx, sy)
                    }
                    val useUniform = aspect != ""fill"" && aspect != ""none""
                    val path = Path()
                    fun mapX(x: Double): Float =
                        if (aspect == ""none"") ((x - minX).dp.toPx() + pad).toFloat()
                        else if (useUniform) (pad + ((x - minX) * scale).toFloat())
                        else (pad + ((x - minX) * sx).toFloat())
                    fun mapY(y: Double): Float =
                        if (aspect == ""none"") ((y - minY).dp.toPx() + pad).toFloat()
                        else if (useUniform) (pad + ((y - minY) * scale).toFloat())
                        else (pad + ((y - minY) * sy).toFloat())
                    path.moveTo(mapX(coords[0].first), mapY(coords[0].second))
                    for (idx in 1 until coords.size) {
                        path.lineTo(mapX(coords[idx].first), mapY(coords[idx].second))
                    }
                    drawPath(
                        path = path,
                        color = stroke,
                        style = Stroke(width = thick.dp.toPx(), join = join)
                    )
                }
            }
        }
        ""GraphicsView"" -> {
            // HOST_PARITY: GraphicsViewAnalogClock — MAUI GraphicsDrawable clock (live DateTime).
            val gw = node.doubleProp(""width"", 300.0).dp
            val gh = node.doubleProp(""height"", 300.0).dp
            var tick by remember { mutableStateOf(0L) }
            LaunchedEffect(Unit) {
                while (true) {
                    kotlinx.coroutines.delay(100)
                    tick = System.currentTimeMillis()
                }
            }
            val tickForce = tick
            Canvas(modifier = Modifier.width(gw).height(gh)) {
                val _force = tickForce
                val now = java.util.Calendar.getInstance()
                val cx = size.width / 2f
                val cy = size.height / 2f
                val scale = minOf(size.width, size.height) / 200f
                val mark = Color(0xFF8C879F)
                val hand = Color(0xFF17151F)
                val second = Color(0xFFF43F5E)
                for (angle in 0 until 360 step 6) {
                    val r = if (angle % 30 == 0) 4f else 2f
                    val rad = Math.toRadians(angle.toDouble()).toFloat()
                    val dx = kotlin.math.sin(rad) * 90f * scale
                    val dy = -kotlin.math.cos(rad) * 90f * scale
                    drawCircle(color = mark, radius = r * scale, center = Offset(cx + dx, cy + dy))
                }
                fun handDeg(deg: Double, y0: Float, y1: Float, color: Color, thick: Float) {
                    val rad = Math.toRadians(deg)
                    val sx = kotlin.math.sin(rad).toFloat()
                    val cy2 = -kotlin.math.cos(rad).toFloat()
                    drawLine(
                        color = color,
                        start = Offset(cx + sx * y0 * scale, cy + cy2 * y0 * scale),
                        end = Offset(cx + sx * y1 * scale, cy + cy2 * y1 * scale),
                        strokeWidth = thick * scale,
                        cap = StrokeCap.Round
                    )
                }
                val h = now.get(java.util.Calendar.HOUR) % 12
                val m = now.get(java.util.Calendar.MINUTE)
                val s = now.get(java.util.Calendar.SECOND)
                val ms = now.get(java.util.Calendar.MILLISECOND)
                handDeg(30.0 * h + m / 2.0, 0f, -50f, hand, 20f)
                handDeg(6.0 * m + s / 10.0, 0f, -70f, hand, 10f)
                handDeg(6.0 * s + ms * 0.006, 10f, -80f, second, 2f)
            }
        }
        ""ScrollView"" -> {
            val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
            val pad = node.doubleProp(""padding"", 0.0).dp
            // orientation: #horizontal is a carousel inside a vertical page scroll.
            // Emitting that as verticalScroll measures a scroll with infinite height and the activity dies on launch.
            val horizontal = node.stringProp(""orientation"").lowercase().contains(""horizontal"")
            val statusTop = if (!horizontal && LocalTalkDSLStatusInset.current)
                WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
            else 0.dp
            if (horizontal) {
                // HOST_PARITY: CarouselIndicatorPosition — carouselPosition:/onCarouselPosition:/carouselDotCount: + Cmd swipe:to:
                val hasPager = node.prop(""carouselPosition"") != null || node.prop(""onCarouselPosition"") != null
                val pages = flattenCarouselPages(node)
                val spacing = node.doubleProp(""spacing"", 0.0).dp
                val contentPad = node.paddingValues()
                if (hasPager && pages.isNotEmpty()) {
                    val animKey = node.prop(""animationKey"")?.let { ssKeyString(it) } ?: """"
                    val dotCountRaw = node.doubleProp(""carouselDotCount"", 0.0).toInt().coerceAtLeast(0)
                    val dots = if (dotCountRaw > 0) dotCountRaw else pages.size
                    val maxDot = (dots - 1).coerceAtLeast(0)
                    val modelPos = node.doubleProp(""carouselPosition"", 0.0).toInt().coerceIn(0, maxDot)
                    val scrollState = rememberScrollState()
                    val density = LocalDensity.current
                    val onPosState = rememberUpdatedState(node.prop(""onCarouselPosition""))
                    val onChangedState = rememberUpdatedState(onChanged)
                    var lastReported by remember(animKey) { mutableIntStateOf(modelPos) }
                    var initialized by remember(animKey) { mutableStateOf(false) }

                    fun pageForDot(dot: Int): Int {
                        val n = pages.size
                        if (n <= 1) return 0
                        if (dots <= 0 || dots >= n) return dot.coerceIn(0, n - 1)
                        if (dots == 1) return 0
                        val clamped = dot.coerceIn(0, maxDot)
                        return (clamped.toDouble() * (n - 1).toDouble() / maxDot.toDouble())
                            .roundToInt()
                            .coerceIn(0, n - 1)
                    }

                    fun targetOffsetForDot(dot: Int, maxPx: Int): Int {
                        val n = pages.size
                        if (maxPx <= 0 || n <= 1) return 0
                        val page = pageForDot(dot)
                        return ((page.toDouble() / (n - 1).toDouble()) * maxPx.toDouble())
                            .roundToInt()
                            .coerceIn(0, maxPx)
                    }

                    fun dotForOffset(px: Int, maxPx: Int): Int {
                        val n = pages.size
                        if (dots <= 1 || maxPx <= 1 || n <= 1) return 0
                        val page = ((px.toDouble() / maxPx.toDouble()) * (n - 1).toDouble())
                            .roundToInt()
                            .coerceIn(0, n - 1)
                        if (dots >= n) return page.coerceIn(0, maxDot)
                        return (page.toDouble() * maxDot.toDouble() / (n - 1).toDouble())
                            .roundToInt()
                            .coerceIn(0, maxDot)
                    }

                    fun swipeDurationMs(distancePx: Int): Int {
                        val distanceDp = with(density) { distancePx.toDp().value }
                        return (distanceDp / 1.6f).roundToInt().coerceIn(220, 680)
                    }

                    LaunchedEffect(scrollState.maxValue) {
                        val maxPx = scrollState.maxValue
                        if (!initialized && maxPx in 1 until Int.MAX_VALUE) {
                            initialized = true
                            if (modelPos > 0) {
                                lastReported = modelPos
                                scrollState.scrollTo(targetOffsetForDot(modelPos, maxPx))
                            }
                        }
                    }

                    LaunchedEffect(scrollState, dots) {
                        snapshotFlow { Pair(scrollState.value, scrollState.maxValue) }
                            .distinctUntilChanged()
                            .collect { (px, maxPx) ->
                                if (maxPx !in 1 until Int.MAX_VALUE) return@collect
                                val dot = dotForOffset(px, maxPx)
                                if (dot != lastReported) {
                                    lastReported = dot
                                    val cb = onPosState.value
                                    if (cb != null) {
                                        ssCallBlock(cb, dot)
                                        onChangedState.value()
                                    }
                                }
                            }
                    }

                    val swipeReq = if (animKey.isNotEmpty()) TalkDSLSwipeBus.latest(animKey) else null
                    var handledSwipeVersion by remember(animKey) { mutableIntStateOf(swipeReq?.version ?: 0) }
                    LaunchedEffect(swipeReq?.version) {
                        val req = swipeReq ?: return@LaunchedEffect
                        if (req.version <= handledSwipeVersion) return@LaunchedEffect
                        handledSwipeVersion = req.version
                        val maxPx = scrollState.maxValue
                        if (maxPx !in 1 until Int.MAX_VALUE) return@LaunchedEffect
                        val clampedDot = req.position.coerceIn(0, maxDot)
                        val targetPx = targetOffsetForDot(clampedDot, maxPx)
                        val dist = kotlin.math.abs(targetPx - scrollState.value)
                        if (dist > 1) {
                            scrollState.animateScrollTo(
                                targetPx,
                                tween(durationMillis = swipeDurationMs(dist), easing = FastOutSlowInEasing)
                            )
                        }
                        if (clampedDot != lastReported) {
                            lastReported = clampedDot
                            val cb = onPosState.value
                            if (cb != null) {
                                ssCallBlock(cb, clampedDot)
                                onChangedState.value()
                            }
                        }
                    }

                    LaunchedEffect(modelPos) {
                        val maxPx = scrollState.maxValue
                        if (!initialized || maxPx !in 1 until Int.MAX_VALUE) return@LaunchedEffect
                        if (modelPos == lastReported) return@LaunchedEffect
                        val targetPx = targetOffsetForDot(modelPos, maxPx)
                        lastReported = modelPos
                        val dist = kotlin.math.abs(targetPx - scrollState.value)
                        if (dist > 1) {
                            scrollState.animateScrollTo(
                                targetPx,
                                tween(durationMillis = swipeDurationMs(dist), easing = FastOutSlowInEasing)
                            )
                        }
                    }

                    // finger swipe snaps the page left edge to the carousel window
                    LaunchedEffect(scrollState, dots) {
                        snapshotFlow { scrollState.isScrollInProgress }
                            .distinctUntilChanged()
                            .collect { inProgress ->
                                if (inProgress) return@collect
                                val maxPx = scrollState.maxValue
                                if (maxPx !in 1 until Int.MAX_VALUE) return@collect
                                val page = dotForOffset(scrollState.value, maxPx)
                                val targetPx = targetOffsetForDot(page, maxPx)
                                val dist = kotlin.math.abs(targetPx - scrollState.value)
                                if (dist > 1) {
                                    scrollState.animateScrollTo(
                                        targetPx,
                                        tween(durationMillis = swipeDurationMs(dist), easing = FastOutSlowInEasing)
                                    )
                                }
                            }
                    }

                    BoxWithConstraints(
                        modifier = Modifier
                            .then(node.horizontalBleedMod())
                            .fillMaxWidth()
                            .then(node.boxSize())
                            .background(bg)
                    ) {
                        val pageWidth = maxWidth
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .horizontalScroll(scrollState),
                            horizontalArrangement = Arrangement.spacedBy(spacing)
                        ) {
                            pages.forEach { page ->
                                Box(Modifier.width(pageWidth)) {
                                    RenderWidget(page, onChanged)
                                }
                            }
                        }
                    }
                } else {
                    Row(
                        modifier = Modifier
                            .then(node.horizontalBleedMod())
                            .fillMaxWidth()
                            .then(node.boxSize())
                            .background(bg)
                            .horizontalScroll(rememberScrollState())
                            .padding(contentPad),
                        horizontalArrangement = Arrangement.spacedBy(spacing)
                    ) {
                        node.children.forEach { child -> RenderGridCellDescendant(child, onChanged) }
                    }
                }
            } else {
                val pageScrollKey = LocalTalkDSLPageKey.current
                val scrollState = remember(pageScrollKey) {
                    ScrollState(if (pageScrollKey.isNotEmpty()) TalkDSLScrollPositions.get(pageScrollKey) else 0)
                }
                if (pageScrollKey.isNotEmpty() && !LocalTalkDSLOutgoingPage.current) {
                    LaunchedEffect(pageScrollKey, scrollState) {
                        snapshotFlow { scrollState.value }
                            .distinctUntilChanged()
                            .collect { pos -> TalkDSLScrollPositions.put(pageScrollKey, pos) }
                    }
                }
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .fillMaxHeight()
                        .background(bg)
                        .padding(pad)
                        .padding(top = statusTop)
                        .verticalScroll(scrollState)
                ) {
                    // HOST_PARITY: GridStarRowInScroll — CollectionView item Grids with rowHeights: *
                    // must wrap. A weighted fillMaxSize child of this unbounded Column measures to 0.
                    CompositionLocalProvider(LocalTalkDSLUnboundedHeight provides true) {
                        node.children.forEach { child -> RenderGridCellDescendant(child, onChanged) }
                    }
                }
            }
        }
        ""VerticalStack"", ""Card"", ""Border"" -> {
            val spacing = node.doubleProp(""spacing"", 8.0).dp
            val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
            val brushStart = parseComposeColor(node.colorProp(""backgroundBrushStart"") ?: node.colorProp(""fillStart""))
            val brushMid = parseComposeColor(node.colorProp(""backgroundBrushMid"") ?: node.colorProp(""fillMid""))
            val brushEnd = parseComposeColor(node.colorProp(""backgroundBrushEnd"") ?: node.colorProp(""fillEnd""))
            val fillKind = node.stringProp(""fillKind"", node.stringProp(""backgroundBrushKind"", """")).trimStart('#').lowercase()
            val border = parseComposeColor(node.colorProp(""borderColor"") ?: node.colorProp(""stroke""))
            val borderWidth = if (node.prop(""borderThickness"") != null)
                node.doubleProp(""borderThickness"", 0.0)
            else
                node.doubleProp(""strokeThickness"", 1.0)
            val defaultRadius = if (node.kind == ""Card"" || node.kind == ""Border"") 10.0 else 0.0
            // HOST_PARITY: BorderAsymmetricCornerRadius
            // MAUI CornerRadius string TL,TR,BL,BR → Compose topStart/topEnd/bottomEnd/bottomStart.
            val shape = node.cornerShape(defaultRadius)
            val radius = node.doubleProp(""cornerRadius"", defaultRadius).dp
            val dashRaw = node.stringProp(""strokeDashArray"", """")
            val opacity = node.doubleProp(""opacity"", 1.0).toFloat().coerceIn(0f, 1f)
            val fixedTile = node.prop(""width"") != null && node.prop(""height"") != null
            val singleImageTile = node.prop(""height"") != null && node.children.size == 1 && node.children[0].kind == ""Image""
            val equal = node.boolProp(""equalChildren"")
            val onTap = node.prop(""onTap"")
            // HOST_PARITY: CardAnimateOnTap — play animateOnTap: (block or dict) then onTap:.
            val tapAnim = node.prop(""animateOnTap"")
            val tapScale = remember { Animatable(1f) }
            val tapRotation = remember { Animatable(0f) }
            val tapAlpha = remember { Animatable(1f) }
            val tapOffsetX = remember { Animatable(0f) }
            val tapScope = rememberCoroutineScope()
            val wrapPass = LocalTalkDSLMeasureWrap.current
            val insetHere = LocalTalkDSLStatusInset.current
            val headerChild = node.children.firstOrNull()?.colorProp(""backgroundColor"") != null
            val passStatusInset = insetHere && equal && headerChild
            val statusTop = if (insetHere && !passStatusInset && node.colorProp(""backgroundColor"") != null)
                WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
            else 0.dp
            // navBar + ScrollView pages need a bounded column + weight on the scroll,
            // or fillMaxHeight() on ScrollView collapses to 0 under unbounded Column max.
            // Only vertical ScrollViews expand vertically; horizontal chip/carousel strips wrap height.
            val hasScrollChild = node.children.any {
                it.kind == ""ScrollView"" && !it.stringProp(""orientation"").lowercase().contains(""horizontal"")
            }
            val hasFillGridChild = !LocalTalkDSLUnboundedHeight.current && node.children.any {
                it.kind == ""Grid"" && it.hasStarRow()
            }
            val inGridCellFill = LocalTalkDSLGridCell.current && !wrapPass &&
                node.prop(""width"") == null && node.prop(""height"") == null
            // A width-less card inside a row sizes to its text. The wrap pass
            // measures that text; the second pass locks the width so a 3px
            // underline fills the word and not the screen.
            // MAUI Border HorizontalOptions=Center/End must wrap (ControlGallery Border demo).
            val alignPack = node.stringProp(""alignment"").trimStart('#').lowercase()
            val packHoriz = alignPack == ""center"" || alignPack == ""end"" || alignPack == ""trailing"" ||
                alignPack == ""start"" || alignPack == ""leading"" || alignPack == ""left"" || alignPack == ""right""
            val widthMod = when {
                node.prop(""width"") != null -> Modifier
                packHoriz -> Modifier.wrapContentWidth()
                wrapPass -> Modifier.wrapContentWidth()
                else -> Modifier.fillMaxWidth()
            }
            Column(
                modifier = Modifier
                    .then(node.marginMod())
                    .then(if (equal || hasScrollChild || hasFillGridChild || inGridCellFill) Modifier.fillMaxSize() else widthMod)
                    .then(node.boxSize())
                    .alpha(opacity)
                    .graphicsLayer {
                        scaleX = tapScale.value
                        scaleY = tapScale.value
                        rotationZ = tapRotation.value
                        translationX = tapOffsetX.value
                        alpha = tapAlpha.value
                        clip = false
                    }
                    .clip(shape)
                    .then(
                        if (border != null && borderWidth > 0.0 && dashRaw.isNotEmpty()) {
                            val intervals = dashRaw.split(',', ' ')
                                .mapNotNull { it.trim().toFloatOrNull() }
                                .toFloatArray()
                            Modifier.drawBehind {
                                if (intervals.isEmpty()) return@drawBehind
                                drawRoundRect(
                                    color = border,
                                    style = Stroke(
                                        width = borderWidth.dp.toPx(),
                                        pathEffect = PathEffect.dashPathEffect(intervals, 0f)
                                    ),
                                    cornerRadius = CornerRadius(radius.toPx(), radius.toPx())
                                )
                            }
                        } else if (border != null && borderWidth > 0.0) Modifier.border(
                            width = borderWidth.dp,
                            color = border,
                            shape = shape
                        ) else Modifier
                    )
                    .then(
                        if (brushStart != null && brushEnd != null) {
                            val brush = if (fillKind.contains(""radial""))
                                Brush.radialGradient(if (brushMid != null) listOf(brushStart, brushMid, brushEnd) else listOf(brushStart, brushEnd))
                            else if (brushMid != null)
                                Brush.linearGradient(
                                    colorStops = arrayOf(0f to brushStart, 0.55f to brushMid, 1f to brushEnd),
                                    start = Offset.Zero,
                                    end = Offset.Infinite
                                )
                            else
                                Brush.linearGradient(
                                    colors = listOf(brushStart, brushEnd),
                                    start = Offset.Zero,
                                    end = Offset.Infinite
                                )
                            Modifier.background(brush, shape)
                        } else Modifier.background(bg, shape)
                    )
                    .padding(top = statusTop)
                    .then(if (onTap != null) Modifier.clickable {
                        tapScope.launch {
                            val spec = talkdslResolveAnimSpec(tapAnim)
                            if (spec != null) {
                                tapRotation.snapTo(0f)
                                talkdslPlayAnim(spec, tapScale, tapRotation, tapAlpha, tapOffsetX, pageWidthPx = 0f)
                                tapRotation.snapTo(0f)
                                tapScale.snapTo(1f)
                                tapAlpha.snapTo(1f)
                                tapOffsetX.snapTo(0f)
                            }
                            ssCallBlock(onTap)
                            onChanged()
                        }
                    } else Modifier)
                    .padding(node.paddingValues()),
                verticalArrangement = if (fixedTile || singleImageTile || ((node.prop(""height"") != null || node.prop(""minHeight"") != null) && node.children.any { it.stringProp(""verticalAlignment"").lowercase().contains(""center"") }))
                    Arrangement.Center
                else if (inGridCellFill && node.stringProp(""verticalAlignment"").lowercase().let { it.contains(""center"") || it.contains(""middle"") })
                    Arrangement.spacedBy(spacing, Alignment.CenterVertically)
                else Arrangement.spacedBy(spacing),
                horizontalAlignment = if (fixedTile || singleImageTile || node.stringProp(""alignment"").lowercase().contains(""center"") || (node.children.size == 1 && node.children[0].stringProp(""alignment"").lowercase().contains(""center"")))
                    Alignment.CenterHorizontally else Alignment.Start
            ) {
                node.children.forEachIndexed { index, child ->
                    val weight = when {
                        child.kind == ""ScrollView"" && !child.stringProp(""orientation"").lowercase().contains(""horizontal"") && hasScrollChild -> 1f
                        child.kind == ""Grid"" && child.hasStarRow() && hasFillGridChild -> 1f
                        !equal -> 0f
                        child.prop(""rowWeight"") != null && child.doubleProp(""rowWeight"", 0.0) <= 0.0 -> 0f
                        child.prop(""rowWeight"") != null -> child.doubleProp(""rowWeight"", 1.0).toFloat()
                        else -> 1f
                    }
                    CompositionLocalProvider(
                        LocalTalkDSLStatusInset provides (passStatusInset && index == 0)
                    ) {
                        val childAlignRaw = child.stringProp(""alignment"").trimStart('#').lowercase()
                        val childAlign = when {
                            childAlignRaw.contains(""center"") -> Alignment.CenterHorizontally
                            childAlignRaw == ""right"" || childAlignRaw == ""end"" || childAlignRaw == ""trailing"" -> Alignment.End
                            else -> null
                        }
                        if (weight > 0f) {
                            Box(Modifier.weight(weight).fillMaxSize()) {
                                RenderGridCellDescendant(child, onChanged)
                            }
                        } else if (childAlign != null) {
                            Box(Modifier.align(childAlign)) {
                                RenderGridCellDescendant(child, onChanged)
                            }
                        } else {
                            RenderGridCellDescendant(child, onChanged)
                        }
                    }
                }
            }
        }
        ""ResponsiveStack"" -> {
            // HOST_PARITY: ResponsiveStackOrientation
            val spacing = node.doubleProp(""spacing"", 8.0).dp
            val bp = node.doubleProp(""breakpoint"", 800.0).toInt()
            val wide = TalkDSLScreen.width >= bp
            if (wide) {
                Row(
                    modifier = Modifier.fillMaxWidth().then(node.marginMod()),
                    horizontalArrangement = Arrangement.spacedBy(spacing)
                ) {
                    node.children.forEach { child -> RenderGridCellDescendant(child, onChanged) }
                }
            } else {
                // HOST_PARITY: ResponsiveStackVerticalFill — MAUI StackLayout children default to Fill.
                Column(
                    modifier = Modifier.fillMaxWidth().then(node.marginMod()),
                    verticalArrangement = Arrangement.spacedBy(spacing)
                ) {
                    node.children.forEach { child ->
                        CompositionLocalProvider(LocalTalkDSLStretchLabel provides (child.kind == ""Label"")) {
                            RenderGridCellDescendant(child, onChanged)
                        }
                    }
                }
            }
        }
        ""HorizontalStack"" -> {
            val spacing = node.doubleProp(""spacing"", 8.0).dp
            val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
            val overlayCentered = LocalTalkDSLOverlayCentered.current
            SubcomposeLayout(
                modifier = Modifier
                    .then(if (overlayCentered) Modifier else Modifier.fillMaxWidth())
                    .then(node.marginMod())
                    .background(bg)
                    .then(node.paddingMod())
            ) { constraints ->
                val gap = spacing.roundToPx()
                val maxH = constraints.maxHeight
                // A hidden child (visible: false) emits no composable. Taking the first
                // slot of that empty composition throws and the activity dies on launch.
                val visibleChildren = node.children.filter { child ->
                    val vis = child.prop(""visible"")
                    vis == null || ssBool(vis)
                }
                val bounded = constraints.hasBoundedWidth && constraints.maxWidth != Constraints.Infinity
                val rowMax = if (bounded) constraints.maxWidth else Constraints.Infinity
                fun intrinsicWidth(child: TalkDSLWidget): Boolean {
                    if (child.prop(""width"") != null) return true
                    val k = child.kind
                    return k == ""Image"" || k == ""Button"" || k == ""RaisedButton"" || k == ""Switch"" || k == ""CheckBox""
                }
                // Measure natural width of Labels too so short tokens (Red/Green/Blue,
                // 'Stacking can also be horizontal.') never wrap mid-word when they fit.
                val labelNatural = visibleChildren.mapIndexed { index, child ->
                    if (!bounded || intrinsicWidth(child) || child.kind != ""Label"") null
                    else subcompose(""nat-$index"") {
                        CompositionLocalProvider(LocalTalkDSLMeasureWrap provides true) {
                            RenderGridCellDescendant(child, onChanged)
                        }
                    }.firstOrNull()?.measure(Constraints(maxWidth = Constraints.Infinity, maxHeight = maxH))
                }
                val placeables = visibleChildren.mapIndexed { index, child ->
                    val lockWrap = !bounded || intrinsicWidth(child)
                    if (!lockWrap) null
                    else {
                        val wrapped = subcompose(""wrap-$index"") {
                            CompositionLocalProvider(LocalTalkDSLMeasureWrap provides true) {
                                RenderGridCellDescendant(child, onChanged)
                            }
                        }.firstOrNull()?.measure(Constraints(maxWidth = Constraints.Infinity, maxHeight = maxH))
                        if (wrapped == null) null
                        else if (!bounded && child.kind == ""HorizontalStack"") wrapped
                        else subcompose(""exact-$index"") {
                            RenderGridCellDescendant(child, onChanged)
                        }.firstOrNull()?.measure(Constraints(
                            minWidth = wrapped.width,
                            maxWidth = wrapped.width,
                            maxHeight = maxH
                        ))
                    }
                }
                val usedFixed = placeables.filterNotNull().sumOf { it.width }
                val totalGaps = gap * (visibleChildren.size - 1).coerceAtLeast(0)
                val labelsNaturalSum = labelNatural.filterNotNull().sumOf { it.width }
                val nonLabelFlex = visibleChildren.indices.count { placeables[it] == null && labelNatural[it] == null }
                val allLabelsFit = bounded && nonLabelFlex == 0 && (usedFixed + labelsNaturalSum + totalGaps <= rowMax)
                val flexCount = if (allLabelsFit) 0 else placeables.count { it == null }
                val leftover = if (!bounded || flexCount <= 0) 0
                    else (rowMax - usedFixed - totalGaps).coerceAtLeast(0)
                val flexShare = if (flexCount <= 0) 0 else leftover / flexCount
                val placed = visibleChildren.mapIndexedNotNull { index, child ->
                    placeables[index] ?: if (allLabelsFit && labelNatural[index] != null) {
                        val nw = labelNatural[index]!!.width
                        subcompose(""fit-$index"") {
                            CompositionLocalProvider(LocalTalkDSLMeasureWrap provides true) {
                                RenderGridCellDescendant(child, onChanged)
                            }
                        }.firstOrNull()?.measure(Constraints(minWidth = nw, maxWidth = nw, maxHeight = maxH))
                    } else subcompose(""flex-$index"") {
                        RenderGridCellDescendant(child, onChanged)
                    }.firstOrNull()?.measure(Constraints(
                        minWidth = 0,
                        maxWidth = flexShare.coerceAtLeast(0),
                        maxHeight = maxH
                    ))
                }
                val contentW = placed.sumOf { it.width } + gap * (placed.size - 1).coerceAtLeast(0)
                val width = if (!overlayCentered && constraints.hasBoundedWidth) constraints.maxWidth
                    else contentW
                val height = placed.maxOfOrNull { it.height } ?: 0
                val packCenter = node.stringProp(""alignment"").lowercase().contains(""center"")
                layout(width, height) {
                    var x = if (packCenter) ((width - contentW) / 2).coerceAtLeast(0) else 0
                    placed.forEach { placeable ->
                        placeable.place(x, ((height - placeable.height) / 2).coerceAtLeast(0))
                        x += placeable.width + gap
                    }
                }
            }
        }
        ""Grid"" -> {
            // HOST_PARITY: Grid2DTracksAndSpans
            val rowSpecRaw = node.stringProp(""rowHeights"", """")
            val colSpecRaw = node.stringProp(""columnWidths"", """")
            val declaredRows = node.doubleProp(""rows"", 1.0).toInt().coerceAtLeast(1)
            val has2DTracks = declaredRows > 1 ||
                rowSpecRaw.isNotBlank() ||
                colSpecRaw.split(',').any { it.trim().equals(""auto"", ignoreCase = true) } ||
                node.children.any {
                    it.doubleProp(""row"", 0.0).toInt() > 0 ||
                        it.doubleProp(""rowSpan"", 1.0).toInt() > 1 ||
                        it.doubleProp(""columnSpan"", 1.0).toInt() > 1
                }
            if (has2DTracks) {
                TalkDSLGrid(node, onChanged)
            } else {
            val spacing = node.doubleProp(""spacing"", 0.0).dp
            val tracks = colSpecRaw
                .split(',')
                .map { it.trim() }
                .filter { it.isNotEmpty() }
            // Fixed tracks such as 500 stay 500. On a phone that is wider than the
            // viewport, star columns keep the screen width and the extras scroll in.
            // weight() cannot do that: a horizontally scrolling row has unbounded width.
            val gridBg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
            val fixedHeight = node.prop(""height"") != null
            val gridTap = node.prop(""onTap"")
            BoxWithConstraints(
                modifier = Modifier
                    .fillMaxWidth()
                    .then(node.boxSize())
                    .then(node.marginMod())
                    .background(gridBg)
                    .then(if (gridTap != null) Modifier.clickable { ssCallBlock(gridTap); onChanged() } else Modifier)
                    .then(node.paddingMod())
            ) {
                val ordered = node.children.filter { child ->
                    val vis = child.prop(""visible"")
                    vis == null || ssBool(vis)
                }.sortedBy { it.doubleProp(""column"", 0.0) }
                val specs = ordered.mapIndexed { index, child ->
                    val col = if (child.prop(""column"") != null) child.doubleProp(""column"", 0.0).toInt() else index
                    val spec = tracks.getOrElse(col) { ""*"" }
                    val star = when {
                        spec.equals(""auto"", ignoreCase = true) -> 0f
                        spec.endsWith(""*"") -> {
                            val raw = spec.dropLast(1)
                            if (raw.isEmpty()) 1f else raw.toFloatOrNull() ?: 1f
                        }
                        spec.toFloatOrNull() != null -> 0f
                        else -> 1f
                    }
                    val fixed = when {
                        spec.equals(""auto"", ignoreCase = true) -> 0.dp
                        spec.toFloatOrNull() != null -> spec.toFloat().dp
                        else -> 0.dp
                    }
                    Triple(child, star, fixed)
                }
                val gapCount = (specs.size - 1).coerceAtLeast(0)
                val avail = (maxWidth - spacing * gapCount).coerceAtLeast(0.dp)
                var fixedSum = 0.dp
                var starSum = 0f
                specs.forEach { (_, star, fixed) ->
                    if (star > 0f) starSum += star else fixedSum += fixed
                }
                val leftover = avail - fixedSum
                val starPool = if (starSum <= 0f) 0.dp
                    else if (leftover > 0.dp) leftover
                    else maxWidth
                // A height: on the grid (the phone tab bar) must not fill the column.
                // fillMaxHeight on that bar consumed the page and left a blank screen.
                val heightMod = if (!fixedHeight && maxHeight.value.isFinite()) Modifier.fillMaxHeight() else Modifier
                var contentPx = 0f
                specs.forEach { (_, star, fixed) ->
                    contentPx += (if (star > 0f) starPool * (star / starSum) else fixed).value
                }
                val contentW = contentPx.dp + spacing * gapCount
                val scroll = if (contentW > maxWidth + 1.dp) Modifier.horizontalScroll(rememberScrollState()) else Modifier
                Row(
                    modifier = heightMod.then(scroll),
                    horizontalArrangement = Arrangement.spacedBy(spacing),
                    verticalAlignment = Alignment.Top
                ) {
                    specs.forEach { (child, star, fixed) ->
                        val w = if (star > 0f) starPool * (star / starSum) else fixed
                        Box(
                            modifier = Modifier.width(w.coerceAtLeast(0.dp)).then(heightMod),
                            contentAlignment = Alignment.CenterStart
                        ) {
                            RenderWidget(child, onChanged)
                        }
                    }
                }
            }
            }
        }
        ""Overlay"" -> {
            // Live parity: base layers size the cell. A layer with alignment or
            // verticalAlignment is placed on top of that cell (hamburger over the
            // search field, centered ribbons). Do NOT fillMaxWidth the box — that
            // made a garden overlay page-wide while the card stayed board-sized.
            fun isPositioned(child: TalkDSLWidget): Boolean {
                val a = child.stringProp(""alignment"").lowercase()
                if (a.contains(""stretch"") || a.contains(""fill"")) return false
                val v = child.stringProp(""verticalAlignment"").lowercase()
                return a.contains(""center"") || a.contains(""middle"") || a.contains(""start"") ||
                    a.contains(""left"") || a.contains(""end"") || a.contains(""right"") ||
                    v.contains(""center"") || v.contains(""middle"") || v.contains(""top"") ||
                    v.contains(""bottom"") || v.contains(""start"") || v.contains(""end"")
            }
            fun layerAlignment(child: TalkDSLWidget): Alignment {
                val a = child.stringProp(""alignment"").lowercase()
                val v = child.stringProp(""verticalAlignment"").lowercase()
                val col = when {
                    a.contains(""end"") || a.contains(""right"") -> 2
                    a.contains(""center"") || a.contains(""middle"") -> 1
                    else -> 0
                }
                val row = when {
                    v.contains(""bottom"") || v.contains(""end"") -> 2
                    v.contains(""top"") || v.contains(""start"") -> 0
                    else -> 1
                }
                return arrayOf(
                    arrayOf(Alignment.TopStart, Alignment.TopCenter, Alignment.TopEnd),
                    arrayOf(Alignment.CenterStart, Alignment.Center, Alignment.CenterEnd),
                    arrayOf(Alignment.BottomStart, Alignment.BottomCenter, Alignment.BottomEnd)
                )[row][col]
            }
            val base = node.children.filterNot(::isPositioned)
            val layers = node.children.filter(::isPositioned)
            // A title bar is only positioned children (centered title, start hamburger).
            // matchParentSize on an empty base collapses that bar to 0 and the title vanishes.
            if (base.isEmpty() && layers.isNotEmpty()) {
                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .wrapContentHeight()
                        .then(node.marginMod())
                        .then(node.boxSize())
                ) {
                    layers.forEach { child ->
                        val centered = child.stringProp(""alignment"").lowercase().let {
                            it.contains(""center"") || it.contains(""middle"")
                        }
                        Box(modifier = Modifier.align(layerAlignment(child))) {
                            CompositionLocalProvider(LocalTalkDSLOverlayCentered provides centered) {
                                RenderWidget(child, onChanged)
                            }
                        }
                    }
                }
            } else {
                Box(
                    modifier = Modifier
                        .wrapContentSize(align = Alignment.Center)
                        .then(node.marginMod())
                        .then(node.boxSize())
                ) {
                    base.forEach { child ->
                        RenderWidget(child, onChanged)
                    }
                    layers.forEach { child ->
                        val centered = child.stringProp(""alignment"").lowercase().let {
                            it.contains(""center"") || it.contains(""middle"")
                        }
                        Box(
                            modifier = Modifier.matchParentSize(),
                            contentAlignment = layerAlignment(child)
                        ) {
                            CompositionLocalProvider(LocalTalkDSLOverlayCentered provides centered) {
                                RenderWidget(child, onChanged)
                            }
                        }
                    }
                }
            }
        }
        ""Hamburger"" -> {
            // MAUI Shell flyout icon: three equal bars. No filled disc.
            val bar = parseComposeColor(node.colorProp(""color"") ?: node.colorProp(""foregroundColor""))
                ?: Color(0xFF0D0D0D)
            val onTap = node.prop(""onTap"")
            Column(
                modifier = Modifier
                    .then(node.marginMod())
                    .defaultMinSize(minWidth = 48.dp, minHeight = 48.dp)
                    // A finger slides a few pixels. clickable cancels past touch slop, and the
                    // drawer swipe (while gestures are on) takes the rest. Any release that
                    // started here is the menu tap.
                    .pointerInput(onTap) {
                        awaitEachGesture {
                            val down = awaitFirstDown(requireUnconsumed = false)
                            down.consume()
                            var released = false
                            while (true) {
                                val event = awaitPointerEvent()
                                val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                if (!change.pressed) {
                                    released = true
                                    change.consume()
                                    break
                                }
                            }
                            if (released && onTap != null) {
                                ssCallBlock(onTap)
                                onChanged()
                            }
                        }
                    }
                    .padding(horizontal = 12.dp, vertical = 10.dp),
                verticalArrangement = Arrangement.spacedBy(5.dp)
            ) {
                repeat(3) {
                    Box(
                        modifier = Modifier
                            .width(18.dp)
                            .height(2.dp)
                            .background(bar, RoundedCornerShape(1.dp))
                    )
                }
            }
        }
        ""CheckBox"" -> {
            val checked = node.boolProp(""isChecked"") || node.boolProp(""isOn"")
            val onChange = node.prop(""onChange"")
            val label = node.stringProp(""text"", """")
            val accent = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF512BD4)
            val cbColors = CheckboxDefaults.colors(
                checkedColor = accent,
                uncheckedColor = accent,
                checkmarkColor = Color.White
            )
            if (label.isNotEmpty()) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    modifier = Modifier.then(node.marginMod()).then(node.boxSize())
                ) {
                    Checkbox(
                        checked = checked,
                        onCheckedChange = { next ->
                            if (onChange != null) {
                                ssCallBlock(onChange, next)
                                onChanged()
                            }
                        },
                        colors = cbColors
                    )
                    Text(label, modifier = Modifier.padding(start = 4.dp))
                }
            } else {
                Checkbox(
                    checked = checked,
                    onCheckedChange = { next ->
                        if (onChange != null) {
                            ssCallBlock(onChange, next)
                            onChanged()
                        }
                    },
                    colors = cbColors,
                    modifier = Modifier.then(node.marginMod()).then(node.boxSize())
                )
            }
        }
        ""RadioButton"" -> {
            // HOST_PARITY: RadioButtonControl — MAUI RadioButton with circle indicator + caption + MVU exclusive group onChange:.
            val checked = node.boolProp(""isChecked"") || node.boolProp(""isOn"")
            val label = node.stringProp(""text"", """")
            val onChange = node.prop(""onChange"")
            val fgProp = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
            val accent = fgProp ?: Color(0xFF512BD4)
            val textColor = fgProp ?: Color(0xFF17151F)
            val selectRadio: () -> Unit = {
                if (!checked && onChange != null) {
                    ssCallBlock(onChange, true)
                    onChanged()
                }
            }
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier
                    .fillMaxWidth()
                    .then(node.marginMod())
                    .then(node.boxSize())
                    .clickable(onClick = selectRadio)
                    .padding(vertical = 2.dp)
            ) {
                RadioButton(
                    selected = checked,
                    onClick = selectRadio,
                    colors = RadioButtonDefaults.colors(
                        selectedColor = accent,
                        unselectedColor = Color(0xFF7B7490)
                    )
                )
                if (label.isNotEmpty()) {
                    Text(
                        text = label,
                        color = textColor,
                        fontSize = 16.sp,
                        modifier = Modifier.padding(start = 4.dp)
                    )
                }
            }
        }
        ""DoughnutChart"" -> TalkDSLDoughnutChart(node)
        ""RadialGaugeChart"" -> TalkDSLRadialGaugeChart(node)
        ""BarGaugeChart"" -> TalkDSLBarGaugeChart(node)
        ""BugBoard"" -> TalkDSLBugBoard(node, onChanged)
        ""LifeBoard"" -> TalkDSLLifeBoard(node, onChanged)
        ""Label"" -> {
            val text = node.stringProp(""text"", """")
            val size = node.doubleProp(""fontSize"", 16.0).sp
            val color = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF1C1C1E)
            val bold = node.boolProp(""bold"")
            val italic = node.boolProp(""italic"")
            val labelBg = parseComposeColor(node.colorProp(""backgroundColor""))
            val labelRadius = node.doubleProp(""cornerRadius"", 0.0).dp
            val alignRaw = node.stringProp(""alignment"").lowercase()
            val textAlign = when {
                alignRaw.contains(""center"") -> TextAlign.Center
                alignRaw.contains(""end"") || alignRaw.contains(""right"") -> TextAlign.End
                else -> TextAlign.Start
            }
            // Overlay-centered ribbons must wrap text — fillMaxWidth under matchParentSize
            // turns TOO BAD into a full-bleed strip. Side-docked chips also wrap (count /
            // role labels) so DockPanel center titles keep their width.
            val overlayCentered = LocalTalkDSLOverlayCentered.current
            val wrapPass = LocalTalkDSLMeasureWrap.current
            val inGridCell = LocalTalkDSLGridCell.current && !wrapPass
            val dockEdge = node.stringProp(""dock"").lowercase()
            val sideDocked = dockEdge.contains(""left"") || dockEdge.contains(""right"")
            val stretchLabel = !wrapPass && !overlayCentered && !sideDocked &&
                (textAlign != TextAlign.Start || LocalTalkDSLStretchLabel.current)
            val onTap = node.prop(""onTap"")
            // HOST_PARITY: LabelUnderline
            val underline = node.boolProp(""underline"")
            val vAlignRaw = node.stringProp(""verticalAlignment"").lowercase()
            if (inGridCell) {
                val cellAlign = when {
                    vAlignRaw.contains(""center"") || vAlignRaw.contains(""middle"") -> when (textAlign) {
                        TextAlign.Center -> Alignment.Center
                        TextAlign.End -> Alignment.CenterEnd
                        else -> Alignment.CenterStart
                    }
                    vAlignRaw.contains(""bottom"") || vAlignRaw.contains(""end"") -> when (textAlign) {
                        TextAlign.Center -> Alignment.BottomCenter
                        TextAlign.End -> Alignment.BottomEnd
                        else -> Alignment.BottomStart
                    }
                    else -> when (textAlign) {
                        TextAlign.Center -> Alignment.TopCenter
                        TextAlign.End -> Alignment.TopEnd
                        else -> Alignment.TopStart
                    }
                }
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .then(node.marginMod())
                        .then(if (labelBg != null) Modifier.background(labelBg, RoundedCornerShape(labelRadius)) else Modifier)
                        .then(if (node.prop(""padding"") != null) node.paddingMod() else Modifier)
                        .then(
                            if (onTap != null) Modifier.clickable {
                                ssCallBlock(onTap)
                                onChanged()
                            } else Modifier
                        ),
                    contentAlignment = cellAlign
                ) {
                    Text(
                        text = text,
                        fontSize = size,
                        color = color,
                        fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal,
                        fontStyle = if (italic) FontStyle.Italic else FontStyle.Normal,
                        fontFamily = talkdslFontFamily(node.stringProp(""fontFamily"", """")),
                        letterSpacing = (node.doubleProp(""characterSpacing"", 0.0) / 100.0 * node.doubleProp(""fontSize"", 16.0)).sp,
                        textAlign = textAlign,
                        maxLines = if (node.prop(""maxLines"") != null) node.doubleProp(""maxLines"", 1.0).toInt().coerceAtLeast(1) else Int.MAX_VALUE,
                        softWrap = node.prop(""maxLines"") == null,
                        overflow = TextOverflow.Clip,
                        textDecoration = if (underline) TextDecoration.Underline else TextDecoration.None
                    )
                }
            } else {
            // HOST_PARITY: LabelFixedSize — width:/height: size the label box like Live.
            val labelMod = Modifier
                .then(node.marginMod())
                .then(if (stretchLabel && node.prop(""width"") == null) Modifier.fillMaxWidth() else Modifier)
                .then(node.boxSize())
                .then(if (node.prop(""maxWidth"") != null) Modifier.widthIn(max = node.doubleProp(""maxWidth"").dp) else Modifier) // HOST_PARITY: LabelMaxWidth
                .then(if (labelBg != null) Modifier.background(labelBg, RoundedCornerShape(labelRadius)) else Modifier)
                .then(if (node.prop(""padding"") != null) node.paddingMod() else Modifier)
                .then(
                    if (onTap != null) Modifier
                        .defaultMinSize(minWidth = 48.dp, minHeight = 48.dp)
                        .clickable {
                            ssCallBlock(onTap)
                            onChanged()
                        }
                    else Modifier
                )
            Text(
                text = text,
                fontSize = size,
                color = color,
                fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal,
                fontStyle = if (italic) FontStyle.Italic else FontStyle.Normal,
                fontFamily = talkdslFontFamily(node.stringProp(""fontFamily"", """")),
                letterSpacing = (node.doubleProp(""characterSpacing"", 0.0) / 100.0 * node.doubleProp(""fontSize"", 16.0)).sp,
                textAlign = textAlign,
                maxLines = if (node.prop(""maxLines"") != null) node.doubleProp(""maxLines"", 1.0).toInt().coerceAtLeast(1) else Int.MAX_VALUE,
                softWrap = node.prop(""maxLines"") == null,
                overflow = TextOverflow.Clip,
                textDecoration = if (underline) TextDecoration.Underline else TextDecoration.None,
                modifier = labelMod
            )
            }
        }
        ""Image"", ""ImageButton"" -> {
            // HOST_PARITY: ImageHeightOnlyAspect — height-only keeps width free (Uniform / Fit).
            val source = node.stringProp(""source"", """")
            val hasW = node.prop(""width"") != null
            val hasH = node.prop(""height"") != null
            val w = node.doubleProp(""width"", 44.0).dp
            val h = node.doubleProp(""height"", 44.0).dp
            val onTap = node.prop(""onTap"")
            val isFill = node.stringProp(""aspect"").lowercase().contains(""fill"")
            // HOST_PARITY: ImageAspectFit — unsized AspectFit fills the layout cell.
            val aspectFit = node.prop(""aspectFit"") != null || node.stringProp(""aspect"").lowercase().contains(""fit"")
            val fitParent = aspectFit && !hasW && !hasH
            val imageBox = Modifier
                .then(if (hasW) Modifier.width(w) else if (isFill || fitParent) Modifier.fillMaxWidth() else Modifier)
                .then(if (hasH) Modifier.height(h) else if (fitParent) Modifier.fillMaxHeight() else if (!hasW) Modifier.height(h) else Modifier)
                .then(
                    if (onTap != null)
                        Modifier.clickable { ssCallBlock(onTap); onChanged() }
                    else Modifier
                )
            val scale = if (isFill) ContentScale.Crop else ContentScale.Fit
            val cleanSrc = source.substringBefore('?').substringBefore('#')
            val leaf = cleanSrc.substringAfterLast('/').substringAfterLast('\\')
            val drawableName = leaf
                .substringBeforeLast('.')
                .lowercase()
                .replace('-', '_')
                .replace(Regex(""[^a-z0-9_]""), ""_"")
            val ctx = LocalContext.current
            val resId = remember(drawableName) {
                if (drawableName.isEmpty()) 0
                else ctx.resources.getIdentifier(drawableName, ""drawable"", ctx.packageName)
            }
            val rot = node.doubleProp(""rotation"", 0.0).toFloat()
            val cycle = (node.prop(""rotateCycle"") as? List<*>)?.mapNotNull { (it as? Number)?.toFloat() }.orEmpty()
            val cycleMs = node.doubleProp(""rotateEvery"", 300.0).toLong().coerceAtLeast(50L)
            var cycleAngle by remember(cycle) { mutableStateOf(if (cycle.isNotEmpty()) cycle[0] else rot) }
            if (cycle.isNotEmpty()) {
                LaunchedEffect(cycle, cycleMs) {
                    var i = 0
                    while (true) {
                        cycleAngle = cycle[i]
                        i = (i + 1) % cycle.size
                        delay(cycleMs)
                    }
                }
            }
            val shownRot = if (cycle.isNotEmpty()) cycleAngle else rot
            val imageMod = imageBox.then(if (shownRot != 0f) Modifier.rotate(shownRot) else Modifier)
            val tint = parseComposeColor(node.colorProp(""tintColor"") ?: node.colorProp(""color""))
            if (resId != 0) {
                Image(
                    painter = painterResource(id = resId),
                    contentDescription = leaf.ifEmpty { null },
                    contentScale = scale,
                    colorFilter = tint?.let { ColorFilter.tint(it) },
                    modifier = imageMod
                )
            } else if (source.startsWith(""http://"") || source.startsWith(""https://"")) {
                var remote by remember(source) { mutableStateOf<androidx.compose.ui.graphics.ImageBitmap?>(null) }
                LaunchedEffect(source) {
                    remote = kotlinx.coroutines.withContext(kotlinx.coroutines.Dispatchers.IO) {
                        talkdslFetchImageBitmap(source)
                    }
                }
                val loaded = remote
                if (loaded != null) {
                    Image(
                        bitmap = loaded,
                        contentDescription = leaf.ifEmpty { null },
                        contentScale = scale,
                        colorFilter = tint?.let { ColorFilter.tint(it) },
                        modifier = imageMod
                    )
                } else {
                    Box(modifier = imageMod)
                }
            } else {
                Box(
                    modifier = Modifier
                        .width(w)
                        .height(h)
                        .background(Color(0xFFE3E0EC), RoundedCornerShape(8.dp)),
                    contentAlignment = Alignment.Center
                ) {
                    Text(""IMG"", color = Color(0xFF5B5670), fontSize = 10.sp)
                }
            }
        }
        ""RaisedButton"" -> {
            // HOST_PARITY: RaisedButtonPress — gradient face lifted on a drop shadow. Held, the face
            // sinks by 0.75 * depth and the shadow fades almost away; a quick tap still plays the
            // whole press. onTap runs after the spring-back so the rebuild cannot cut it short.
            fun shade(c: Color, amount: Float): Color = if (amount >= 0f)
                Color(c.red + (1f - c.red) * amount, c.green + (1f - c.green) * amount, c.blue + (1f - c.blue) * amount, c.alpha)
            else
                Color(c.red * (1f + amount), c.green * (1f + amount), c.blue * (1f + amount), c.alpha)
            val face = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color(0xFFE0E0E0)
            val ink = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF1C1C1E)
            val edgeColor = parseComposeColor(node.colorProp(""borderColor"")) ?: shade(face, -0.35f)
            val depth = node.doubleProp(""depth"", 4.0).coerceAtLeast(0.0).toFloat()
            val pressMs = node.doubleProp(""pressAnimationMs"", 80.0).coerceAtLeast(0.0).toInt()
            val cornerDp = node.doubleProp(""cornerRadius"", 12.0).toFloat()
            val shape = RoundedCornerShape(cornerDp.dp)
            val fontSize = node.doubleProp(""fontSize"", 16.0).let { if (it > 0.0) it else 16.0 }
            val stretch = node.stringProp(""alignment"").contains(""stretch"")
            val enabled = node.prop(""enabled"")?.let { ssBool(it) } ?: true
            val onTap = node.prop(""onTap"")
            // shadowEdges: top/bottom/left/right, all, or none (default bottom + right).
            // Elevation shadows always fall downward, so the shadow is a drawn shadow layer.
            val edgesRaw = node.prop(""shadowEdges"")
            val edgesText = ((edgesRaw as? List<*>)?.joinToString("" "") { ssAsString(it) }
                ?: (if (edgesRaw == null) """" else ssAsString(edgesRaw))).lowercase()
            val shadowOn = !edgesText.contains(""none"")
            val allEdges = edgesText.contains(""all"")
            var edgeL = allEdges || edgesText.contains(""left"")
            var edgeR = allEdges || edgesText.contains(""right"")
            val edgeT = allEdges || edgesText.contains(""top"")
            var edgeB = allEdges || edgesText.contains(""bottom"")
            if (!edgeL && !edgeR && !edgeT && !edgeB) { edgeR = true; edgeB = true }
            val dirX = if (shadowOn) (if (edgeR) 1f else 0f) - (if (edgeL) 1f else 0f) else 0f
            val dirY = if (shadowOn) (if (edgeB) 1f else 0f) - (if (edgeT) 1f else 0f) else 0f
            val faceArgb = android.graphics.Color.argb(
                (face.alpha * 255f).toInt(), (face.red * 255f).toInt(), (face.green * 255f).toInt(), (face.blue * 255f).toInt())
            val press = remember { Animatable(0f) }
            val tapAnim = node.prop(""animateOnTap"")
            val tapScale = remember { Animatable(1f) }
            val tapRotation = remember { Animatable(0f) }
            val tapAlpha = remember { Animatable(1f) }
            val tapOffsetX = remember { Animatable(0f) }
            val scope = rememberCoroutineScope()
            // animateOnTap: plays after the spring-back, then onTap runs.
            suspend fun runTap() {
                if (tapAnim != null) {
                    tapRotation.snapTo(0f)
                    talkdslPlayAnim(tapAnim, tapScale, tapRotation, tapAlpha, tapOffsetX, pageWidthPx = 0f)
                    tapRotation.snapTo(0f)
                    tapScale.snapTo(1f)
                    tapAlpha.snapTo(1f)
                    tapOffsetX.snapTo(0f)
                }
                if (onTap != null) {
                    ssCallBlock(onTap)
                    onChanged()
                }
            }
            if (node.boolProp(""nativePress"")) {
                // HOST_PARITY: RaisedButtonNativePress — Material Button owns the press: its
                // interactionSource reports isPressed and buttonElevation animates the shadow
                // (always downward). onClick fires on release, so the tap waits for the settle.
                val source = remember { MutableInteractionSource() }
                val isPressed by source.collectIsPressedAsState()
                val sink by animateDpAsState(
                    targetValue = if (isPressed) (depth * 0.75f).dp else 0.dp,
                    animationSpec = tween(pressMs),
                    label = ""raisedNativeSink""
                )
                Button(
                    onClick = {
                        scope.launch {
                            delay(pressMs.toLong())
                            runTap()
                        }
                    },
                    enabled = enabled,
                    interactionSource = source,
                    shape = shape,
                    colors = ButtonDefaults.buttonColors(containerColor = face, contentColor = ink),
                    elevation = ButtonDefaults.buttonElevation(
                        defaultElevation = if (shadowOn) depth.dp else 0.dp,
                        pressedElevation = if (shadowOn) (depth * 0.15f).dp else 0.dp
                    ),
                    border = BorderStroke(1.dp, edgeColor),
                    contentPadding = node.paddingValues(default = 10f),
                    modifier = Modifier
                        .then(node.marginMod())
                        .then(if (stretch && node.prop(""width"") == null) Modifier.fillMaxWidth() else Modifier.wrapContentWidth())
                        .then(node.boxSize())
                        .offset(x = sink * dirX, y = sink * dirY)
                        .graphicsLayer {
                            rotationZ = tapRotation.value
                            scaleX = tapScale.value
                            scaleY = tapScale.value
                            alpha = tapAlpha.value
                        }
                ) {
                    Text(
                        text = node.stringProp(""text"", """"),
                        color = ink,
                        fontSize = fontSize.sp,
                        fontWeight = if (node.boolProp(""bold"")) FontWeight.Bold else FontWeight.Normal,
                        textAlign = TextAlign.Center
                    )
                }
            } else Box(
                contentAlignment = Alignment.Center,
                modifier = Modifier
                    .then(node.marginMod())
                    .then(if (stretch && node.prop(""width"") == null) Modifier.fillMaxWidth() else Modifier.wrapContentWidth())
                    .then(node.boxSize())
                    .graphicsLayer {
                        val p = press.value
                        translationX = (dirX * depth * 0.75f * p).dp.toPx() + tapOffsetX.value
                        translationY = (dirY * depth * 0.75f * p).dp.toPx()
                        rotationZ = tapRotation.value
                        scaleX = tapScale.value
                        scaleY = tapScale.value
                        alpha = tapAlpha.value
                        clip = false
                    }
                    .drawBehind {
                        if (!shadowOn) return@drawBehind
                        val p = press.value
                        val lift = (depth * (1f - 0.85f * p)).dp.toPx()
                        val blur = ((depth * (1.5f - 1.25f * p)).dp.toPx() / 2f).coerceAtLeast(0.5f)
                        val alpha = ((0.35f - 0.27f * p) * 255f).toInt().coerceIn(0, 255)
                        val paint = android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG)
                        paint.color = faceArgb
                        paint.setShadowLayer(blur, dirX * lift, dirY * lift, android.graphics.Color.argb(alpha, 0, 0, 0))
                        val r = cornerDp.dp.toPx()
                        drawContext.canvas.nativeCanvas.drawRoundRect(0f, 0f, size.width, size.height, r, r, paint)
                    }
                    .background(Brush.verticalGradient(listOf(shade(face, 0.25f), face, shade(face, -0.15f))), shape)
                    .border(1.dp, edgeColor, shape)
                    .pointerInput(onTap, enabled) {
                        if (!enabled) return@pointerInput
                        awaitEachGesture {
                            val down = awaitFirstDown(requireUnconsumed = false)
                            down.consume()
                            val pressJob = scope.launch { press.animateTo(1f, tween(pressMs)) }
                            var released = false
                            var inside = true
                            while (true) {
                                val event = awaitPointerEvent()
                                val change = event.changes.firstOrNull { it.id == down.id } ?: break
                                val pos = change.position
                                inside = pos.x >= 0f && pos.y >= 0f && pos.x <= size.width && pos.y <= size.height
                                if (!change.pressed) {
                                    released = true
                                    change.consume()
                                    break
                                }
                            }
                            val tap = released && inside
                            scope.launch {
                                pressJob.join()
                                press.animateTo(0f, tween(pressMs))
                                if (tap) runTap()
                            }
                        }
                    }
                    .padding(node.paddingValues(default = 10f))
            ) {
                Text(
                    text = node.stringProp(""text"", """"),
                    color = ink,
                    fontSize = fontSize.sp,
                    fontWeight = if (node.boolProp(""bold"")) FontWeight.Bold else FontWeight.Normal,
                    textAlign = TextAlign.Center
                )
            }
        }
        ""Button"" -> {
            val text = node.stringProp(""text"", ""Button"")
            val bg = parseComposeColor(node.colorProp(""backgroundColor""))
            val fg = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF007AFF)
            val transparent = bg == null || bg.alpha < 0.05f
            val onTap = node.prop(""onTap"")
            // HOST_PARITY: WidgetEnabled
            val buttonEnabled = node.prop(""enabled"")?.let { ssBool(it) } ?: true
            val shape = RoundedCornerShape(node.doubleProp(""cornerRadius"", if (transparent) 0.0 else 8.0).dp)
            // padding may be '20,0' (Play again) — use PaddingValues from the same parser as marginMod.
            val padValues = node.paddingValues(default = 8f)
            val stretch = node.stringProp(""alignment"").contains(""stretch"")
            val swipeAction = LocalTalkDSLSwipeAction.current
            val edge = node.dockEdge()
            val fontSize = node.doubleProp(""fontSize"", 0.0)
            val bold = node.boolProp(""bold"")
            val imageSource = node.stringProp(""imageSource"", """")
            val contentLayout = node.stringProp(""contentLayout"", ""left"").removePrefix(""#"").lowercase()
            val imageOnTop = contentLayout == ""top"" || contentLayout == ""bottom""
            val minW = node.doubleProp(""minimumWidth"", 0.0)
            // Margin must be OUTSIDE height/width — Compose chain is outer→inner; height then
            // padding(top:110) collapses Play again to 0×0 (110 > 44).
            val buttonMod = when (edge) {
                ""left"", ""right"" ->
                    node.marginMod().then(Modifier.fillMaxHeight()).then(node.boxSize())
                ""top"", ""bottom"" ->
                    node.marginMod().then(Modifier.fillMaxWidth()).then(node.boxSize())
                else ->
                    node.marginMod()
                        .then(when {
                            swipeAction -> Modifier.fillMaxHeight()
                            stretch -> Modifier.fillMaxWidth()
                            else -> Modifier.wrapContentWidth()
                        })
                        .then(if (minW > 0.0) Modifier.widthIn(min = minW.dp) else Modifier)
                        .then(node.boxSize())
            }
            val label = @Composable {
                Text(
                    text = text,
                    color = fg,
                    fontSize = (if (fontSize > 0.0) fontSize else 16.0).sp,
                    fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal,
                    fontFamily = talkdslFontFamily(node.stringProp(""fontFamily"", """")),
                    letterSpacing = (node.doubleProp(""characterSpacing"", 0.0) / 100.0 * (if (fontSize > 0.0) fontSize else 16.0)).sp,
                    maxLines = 2,
                    softWrap = true,
                    overflow = TextOverflow.Ellipsis,
                    textAlign = TextAlign.Center
                )
            }
            val buttonBody = @Composable {
                if (imageSource.isEmpty()) {
                    label()
                } else if (imageSource.startsWith(""fonticon:"", ignoreCase = true)) {
                    val spec = imageSource.removePrefix(""fonticon:"").removePrefix(""FONTICON:"")
                    val bar = spec.lastIndexOf('|')
                    val glyph = if (bar >= 0) spec.substring(0, bar) else spec
                    val iconW = node.doubleProp(""imageWidth"", 20.0)
                    val icon = @Composable {
                        Text(
                            text = glyph,
                            color = fg,
                            fontSize = iconW.sp,
                            fontFamily = talkdslFontFamily(""MaterialIcons"")
                        )
                    }
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        icon()
                        label()
                    }
                } else {
                    val leaf = imageSource.substringAfterLast('/').substringAfterLast('\\')
                    val drawableName = leaf.substringBeforeLast('.').lowercase().replace('-', '_').replace(Regex(""[^a-z0-9_]""), ""_"")
                    val ctx = LocalContext.current
                    val resId = remember(drawableName) {
                        if (drawableName.isEmpty()) 0 else ctx.resources.getIdentifier(drawableName, ""drawable"", ctx.packageName)
                    }
                    val iconW = node.doubleProp(""imageWidth"", 56.0).dp
                    val iconH = node.doubleProp(""imageHeight"", 56.0).dp
                    val icon = @Composable {
                        if (resId != 0) {
                            Image(painter = painterResource(id = resId), contentDescription = leaf, modifier = Modifier.width(iconW).height(iconH))
                        } else {
                            Box(Modifier.width(iconW).height(iconH))
                        }
                    }
                    if (imageOnTop) {
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            if (contentLayout != ""bottom"") icon()
                            label()
                            if (contentLayout == ""bottom"") icon()
                        }
                    } else {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            if (contentLayout == ""right"") { label(); icon() } else { icon(); label() }
                        }
                    }
                }
            }
            val stroke = parseComposeColor(node.colorProp(""borderColor""))
            val strokeW = node.doubleProp(""borderThickness"", 0.0)
            val outlined = if (stroke != null && strokeW > 0.0)
                Modifier.border(strokeW.dp, stroke, shape) else Modifier
            // HOST_PARITY: WidgetEnabled — Disabled VisualState fill and caption.
            val disabledBg = parseComposeColor(node.colorProp(""disabledBackgroundColor""))
            val disabledFg = parseComposeColor(node.colorProp(""disabledForegroundColor"")) ?: fg
            // HOST_PARITY: MediaPick — MAUI MediaPicker.PickVideosAsync → Photo Picker; the content:// URI goes to onMediaPicked:.
            val pickMedia = node.stringProp(""pickMedia"", """").trimStart('#').lowercase()
            val onPicked = node.prop(""onMediaPicked"")
            val mediaLauncher = if (pickMedia.isEmpty()) null else androidx.activity.compose.rememberLauncherForActivityResult(
                androidx.activity.result.contract.ActivityResultContracts.PickVisualMedia()
            ) { uri ->
                if (uri != null && onPicked != null) {
                    ssCallBlock(onPicked, uri.toString())
                    onChanged()
                }
            }
            val pickIfAsked = {
                mediaLauncher?.launch(androidx.activity.result.PickVisualMediaRequest(
                    if (pickMedia == ""image"") androidx.activity.result.contract.ActivityResultContracts.PickVisualMedia.ImageOnly
                    else androidx.activity.result.contract.ActivityResultContracts.PickVisualMedia.VideoOnly
                ))
            }
            // HOST_PARITY: ButtonPressedChrome — Material3 Button ripple is the press indication.
            if (transparent) {
                TextButton(
                    onClick = {
                        pickIfAsked()
                        if (onTap != null) ssCallBlock(onTap)
                        onChanged()
                    },
                    enabled = buttonEnabled,
                    modifier = buttonMod.then(outlined),
                    contentPadding = padValues,
                    colors = ButtonDefaults.textButtonColors(
                        contentColor = fg,
                        disabledContentColor = disabledFg,
                        containerColor = Color.Transparent
                    )
                ) { buttonBody() }
            } else {
                Button(
                    onClick = {
                        pickIfAsked()
                        if (onTap != null) ssCallBlock(onTap)
                        onChanged()
                    },
                    enabled = buttonEnabled,
                    modifier = buttonMod,
                    contentPadding = padValues,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = bg ?: Color(0xFF512BD4),
                        contentColor = fg,
                        disabledContainerColor = disabledBg ?: (bg ?: Color(0xFF512BD4)),
                        disabledContentColor = disabledFg
                    ),
                    shape = shape
                ) { buttonBody() }
            }
        }
        ""TextField"" -> {
            val modelText = node.stringProp(""text"", """")
            val onChange = node.prop(""onChange"")
            val onSubmit = node.prop(""onSubmit"")
            val selectAll = node.boolProp(""selectAllOnFocus"")
            // MAUI Editor → multiline: true (AcceptsReturn + top-aligned text).
            // HOST_PARITY: EditorMultilineTop
            val isMultiline = node.boolProp(""multiline"") || node.boolProp(""acceptsReturn"")
            val idleBorder = parseComposeColor(node.colorProp(""borderColor"") ?: node.colorProp(""stroke""))
            val focusBorderProp = parseComposeColor(node.colorProp(""focusBorderColor""))
            // MAUI Entry BorderStyle.None: no idle stroke; dark focus ring unless focusBorderColor: set.
            val idleBorderless = idleBorder == null
            val focusBorder = focusBorderProp ?: if (idleBorderless) Color(0xFF1C1C1E) else Color(0xFF007AFF)
            val focusManager = LocalFocusManager.current
            val keyboard = LocalSoftwareKeyboardController.current
            var tfv by remember {
                mutableStateOf(TextFieldValue(modelText, TextRange(modelText.length)))
            }
            var focused by remember { mutableStateOf(false) }
            val activeBorder = if (focused) focusBorder else idleBorder
            // HOST_PARITY: TextFieldColorToFluentResources — Trigger EnterActions/ExitActions
            // (FadeTriggerAction) → animateOnFocus:/animateOnBlur: colorTo tween the field fill.
            // The tween owns the container color; a new focus change retargets from the current color.
            val focusAnimSpec = node.prop(""animateOnFocus"")
            val blurAnimSpec = node.prop(""animateOnBlur"")
            fun colorToTarget(spec: Any?): Color? =
                if (spec != null && talkdslAnimKind(spec) == ""colorto"")
                    parseComposeColor(ssColor(ssAt(spec, ""background"")))
                else null
            val focusFadeBg = colorToTarget(focusAnimSpec)
            val blurFadeBg = colorToTarget(blurAnimSpec)
            val fadeOwnsFill = focusFadeBg != null || blurFadeBg != null
            val fadeIdleBg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.White
            val fadeFill = remember { androidx.compose.animation.Animatable(fadeIdleBg) }
            var fadeStarted by remember { mutableStateOf(false) }
            LaunchedEffect(focused) {
                if (!fadeOwnsFill) return@LaunchedEffect
                if (!fadeStarted && !focused) return@LaunchedEffect
                fadeStarted = true
                val spec = if (focused) focusAnimSpec else blurAnimSpec
                val target = (if (focused) focusFadeBg else blurFadeBg) ?: return@LaunchedEffect
                fadeFill.animateTo(
                    target,
                    tween(durationMillis = talkdslAnimMs(spec), easing = talkdslAnimEasing(spec))
                )
            }
            // Always hide Material underline — TalkDSL owns the stroke (focus-only by default).
            val hideIndicator = true
            // Keep Compose text in sync when MVU model text changes (without clobbering selection).
            // HOST_PARITY: SearchBarTextFieldInPlacePatch — remember(tfv) retains focus across onChange.
            LaunchedEffect(modelText) {
                if (modelText != tfv.text) {
                    tfv = TextFieldValue(modelText, TextRange(modelText.length))
                }
            }
            // Select-all must run after focus settles; onFocusChanged alone is flaky on Android.
            LaunchedEffect(focused, selectAll, modelText) {
                if (focused && selectAll && tfv.text.isNotEmpty()) {
                    delay(16)
                    tfv = tfv.copy(selection = TextRange(0, tfv.text.length))
                }
            }
            fun fireSubmit() {
                if (onSubmit == null) return
                ssCallBlock(onSubmit)
                keyboard?.hide()
                focusManager.clearFocus()
                onChanged()
            }
            fun isSubmitKey(e: androidx.compose.ui.input.key.KeyEvent): Boolean =
                !isMultiline &&
                    (e.key == Key.Enter || e.key == Key.NumPadEnter) &&
                    (e.type == KeyEventType.KeyUp || e.type == KeyEventType.KeyDown)
            TextField(
                value = tfv,
                onValueChange = { incoming ->
                    // Soft keyboards / adb sometimes insert '\n' instead of IME Done (Entry only).
                    if (!isMultiline && (incoming.text.contains('\n') || incoming.text.contains('\r'))) {
                        val cleaned = incoming.text.replace(""\r"", """").replace(""\n"", """")
                        tfv = incoming.copy(text = cleaned, selection = TextRange(cleaned.length))
                        if (onChange != null) ssCallBlock(onChange, cleaned)
                        onChanged()
                        fireSubmit()
                        return@TextField
                    }
                    tfv = incoming
                    if (onChange != null) ssCallBlock(onChange, incoming.text)
                    onChanged()
                },
                singleLine = !isMultiline,
                keyboardOptions = KeyboardOptions(
                    imeAction = if (isMultiline) ImeAction.Default
                        else if (node.boolProp(""searchBar"")) ImeAction.Search
                        else ImeAction.Done,
                    keyboardType = KeyboardType.Text
                ),
                keyboardActions = KeyboardActions(
                    onDone = { fireSubmit() },
                    onGo = { fireSubmit() },
                    onSend = { fireSubmit() },
                    onSearch = { fireSubmit() }
                ),
                // borderColor: idle; focusBorderColor: focused. Hide Material indicator under custom stroke.
                shape = RoundedCornerShape(node.doubleProp(""cornerRadius"", if (node.boolProp(""searchBar"")) 20.0 else 0.0).dp),
                leadingIcon = if (node.boolProp(""searchBar"")) {
                    {
                        Canvas(modifier = Modifier.size(18.dp)) {
                            val strokeW = 1.8.dp.toPx()
                            val r = size.minDimension * 0.34f
                            val cx = size.width * 0.42f
                            val cy = size.height * 0.42f
                            drawCircle(
                                color = Color(0xFF5B5670),
                                radius = r,
                                center = Offset(cx, cy),
                                style = Stroke(width = strokeW)
                            )
                            val d = r * 0.72f
                            drawLine(
                                color = Color(0xFF5B5670),
                                start = Offset(cx + d, cy + d),
                                end = Offset(size.width * 0.90f, size.height * 0.90f),
                                strokeWidth = strokeW,
                                cap = StrokeCap.Round
                            )
                        }
                    }
                } else null,
                // HOST_PARITY: SearchBarClearButton — trailing Clear (×) when text is present.
                trailingIcon = if (node.boolProp(""searchBar"") && tfv.text.isNotEmpty()) {
                    {
                        Text(
                            ""✕"",
                            color = Color(0xFF8E8E93),
                            modifier = Modifier.clickable {
                                tfv = TextFieldValue("""", TextRange(0))
                                if (onChange != null) ssCallBlock(onChange, """")
                                onChanged()
                            }
                        )
                    }
                } else null,
                colors = if (hideIndicator) {
                    // HOST_PARITY: TextFieldPropertyTrigger — IsFocused → focusBackgroundColor:
                    val idleBg = if (fadeOwnsFill) fadeFill.value
                        else parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.White
                    val focusBg = if (fadeOwnsFill) fadeFill.value
                        else parseComposeColor(node.colorProp(""focusBackgroundColor"")) ?: idleBg
                    TextFieldDefaults.colors(
                        focusedContainerColor = focusBg,
                        unfocusedContainerColor = idleBg,
                        disabledContainerColor = idleBg,
                        focusedIndicatorColor = Color.Transparent,
                        unfocusedIndicatorColor = Color.Transparent,
                        disabledIndicatorColor = Color.Transparent,
                        cursorColor = Color(0xFF2B2420)
                    )
                } else {
                    TextFieldDefaults.colors()
                },
                textStyle = TextStyle(
                    fontSize = node.doubleProp(""fontSize"", 16.0).sp,
                    fontFamily = talkdslFontFamily(node.stringProp(""fontFamily"", """")),
                    letterSpacing = (node.doubleProp(""characterSpacing"", 0.0) / 100.0 * node.doubleProp(""fontSize"", 16.0)).sp,
                    color = if (focused)
                        (parseComposeColor(node.colorProp(""focusForegroundColor""))
                            ?: parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                            ?: Color(0xFF1C1C1E))
                    else
                        (parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                            ?: Color(0xFF1C1C1E))
                ),
                placeholder = {
                    val ph = node.stringProp(""placeholder"", """")
                    val phColor = if (focused)
                        (parseComposeColor(node.colorProp(""focusPlaceholderColor""))
                            ?: parseComposeColor(node.colorProp(""placeholderColor""))
                            ?: Color.Unspecified)
                    else
                        (parseComposeColor(node.colorProp(""placeholderColor"")) ?: Color.Unspecified)
                    if (ph.isNotEmpty()) Text(
                        ph,
                        color = phColor,
                        fontSize = node.doubleProp(""fontSize"", 16.0).sp,
                        fontFamily = talkdslFontFamily(node.stringProp(""fontFamily"", """"))
                    )
                },
                modifier = Modifier
                    .then(node.marginMod())
                    .fillMaxWidth()
                    .then(
                        if (node.prop(""height"") != null && !node.boolProp(""searchBar""))
                            Modifier.height(node.doubleProp(""height"").dp)
                        else if (isMultiline)
                            Modifier.heightIn(min = 120.dp).fillMaxHeight()
                        else Modifier
                    )
                    .onFocusChanged { st ->
                        val was = focused
                        focused = st.isFocused
                        if (st.isFocused && !was) {
                            ssCallBlock(node.prop(""onFocus""))
                            onChanged()
                        } else if (!st.isFocused && was) {
                            ssCallBlock(node.prop(""onBlur""))
                            onChanged()
                        }
                    }
                    .onPreviewKeyEvent { e ->
                        if (isSubmitKey(e)) {
                            if (e.type == KeyEventType.KeyUp) fireSubmit()
                            true
                        } else false
                    }
                    .onKeyEvent { e ->
                        if (isSubmitKey(e)) {
                            if (e.type == KeyEventType.KeyUp) fireSubmit()
                            true
                        } else false
                    }
                    .then(
                        if (activeBorder != null)
                            Modifier.border(
                                when {
                                    focused && focusBorderProp != null -> 3.dp
                                    focused && idleBorderless -> 1.dp
                                    focused -> 2.dp
                                    else -> 2.dp
                                },
                                activeBorder,
                                RoundedCornerShape(8.dp)
                            )
                        else if (!isMultiline)
                            Modifier.drawBehind {
                                val y = size.height - 1.dp.toPx()
                                drawLine(
                                    color = Color(0xFFD5D1E0),
                                    start = Offset(0f, y),
                                    end = Offset(size.width, y),
                                    strokeWidth = 1.dp.toPx()
                                )
                            }
                        else Modifier
                    )
            )
        }
        ""DatePicker"" -> TalkDSLDatePicker(node, onChanged)
        ""TimePicker"" -> TalkDSLTimePicker(node, onChanged)
        ""Picker"" -> TalkDSLPicker(node, onChanged)
        ""Stepper"" -> TalkDSLStepper(node, onChanged)
        ""Switch"" -> {
            val on = node.boolProp(""isOn"") || node.boolProp(""isChecked"")
            val label = node.stringProp(""text"", """")
            val onChange = node.prop(""onChange"")
            val accent = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
            val swColors = if (accent != null) SwitchDefaults.colors(
                checkedThumbColor = Color.White,
                checkedTrackColor = accent
            ) else SwitchDefaults.colors()
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (label.isNotEmpty()) {
                    Text(label, modifier = Modifier.padding(end = 8.dp))
                }
                Switch(
                    checked = on,
                    onCheckedChange = { next ->
                        if (onChange != null) ssCallBlock(onChange, next)
                        onChanged()
                    },
                    colors = swColors
                )
            }
        }
        ""Spinner"", ""ActivityIndicator"" -> {
            // HOST_PARITY: ActivityIndicatorIsRunning — MAUI IsRunning circular spinner (Spinner kind).
            val running = node.boolProp(""isRunning"")
            val accent = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF512BD4)
            if (running) {
                CircularProgressIndicator(
                    color = accent,
                    strokeWidth = 3.dp,
                    modifier = Modifier.size(36.dp)
                )
            } else {
                Spacer(modifier = Modifier.size(36.dp))
            }
        }
        ""Spacer"" -> {
            val min = node.doubleProp(""minLength"", 12.0).dp
            val bg = parseComposeColor(node.colorProp(""backgroundColor""))
            val hasW = node.prop(""width"") != null
            val hasH = node.prop(""height"") != null
            val w = if (hasW) node.doubleProp(""width"", 12.0).dp else min
            val h = if (hasH) node.doubleProp(""height"", 12.0).dp else min
            if (bg != null) {
                Box(
                    modifier = Modifier
                        .then(node.marginMod())
                        .width(w)
                        .height(h)
                        .clip(node.cornerShape(0.0))
                        .background(bg)
                )
            } else {
                Spacer(modifier = Modifier.width(w).height(h))
            }
        }
        ""ListView"" -> {
            val items = (node.prop(""items"") as? List<*>) ?: emptyList<Any?>()
            val selected = ssAsString(node.prop(""selectedItem""))
            val onSelect = node.prop(""onSelect"") ?: node.prop(""onTap"")
            val itemFg = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF1C1C1E)
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(width = 1.dp, color = Color(0xFFC6C6C8))
                    .background(Color.White)
            ) {
                items.forEachIndexed { idx, item ->
                    val label = ssAsString(item)
                    val isSelected = selected.isNotEmpty() && label == selected
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .background(if (isSelected) Color(0xFFD1D1D6) else Color.White)
                            .clickable {
                                if (onSelect != null) ssCallBlock(onSelect, item)
                                onChanged()
                            }
                            .padding(horizontal = 16.dp, vertical = 12.dp)
                            .then(
                                if (idx == items.lastIndex) Modifier
                                else Modifier.border(width = 0.dp, color = Color.Transparent)
                            )
                    ) {
                        Column {
                            Text(text = label, color = itemFg, fontSize = 17.sp)
                            if (idx != items.lastIndex) {
                                Spacer(modifier = Modifier.height(0.dp))
                            }
                        }
                    }
                    if (idx != items.lastIndex) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(1.dp)
                                .background(Color(0xFFC6C6C8))
                        )
                    }
                }
            }
        }
        ""DockPanel"" -> TalkDSLDock(node, onChanged)
        ""AbsoluteLayout"" -> TalkDSLAbsoluteLayout(node, onChanged)
        ""Flyout"" -> TalkDSLFlyout(node, onChanged)
        ""TabBar"" -> {
            // HOST_PARITY: TabBarSelectionSlide — MAUI Mac floating capsule; selection thumb slides.
            val items = (node.prop(""items"") as? List<*>) ?: emptyList<Any?>()
            val selectedName = node.stringProp(""selectedItem"", """")
            val selectedColor = parseComposeColor(node.colorProp(""selectedColor"")) ?: Color(0xFF512BD4)
            val labelColor = Color(0xFF17151F)
            val onSelect = node.prop(""onSelect"")
            val thumb = Color(0xFFE4E1EB)
            val chrome = Color(0xFFF5F3F9)
            val selectedIdx = items.indexOfFirst { item ->
                val name = when (item) {
                    is Map<*, *> -> ssAsString(item[TalkDSLSymbol(""name"")] ?: item[""name""] ?: """")
                    else -> ssAsString(item)
                }
                name == selectedName
            }.let { if (it < 0) 0 else it }
            val count = items.size.coerceAtLeast(1)
            val slotW = 76.dp
            val clusterW = slotW * count
            Box(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(start = 14.dp, end = 14.dp, top = 8.dp, bottom = 14.dp),
                contentAlignment = Alignment.Center
            ) {
                BoxWithConstraints(
                    modifier = Modifier
                        .width(clusterW + 16.dp)
                        .clip(RoundedCornerShape(32.dp))
                        .background(chrome)
                        .border(1.dp, Color(0xFFE3E0EC), RoundedCornerShape(32.dp))
                        .padding(horizontal = 8.dp, vertical = 6.dp)
                ) {
                    // HOST_PARITY: TabBarSelectionSlide — soft slide (Live does full liquid morph).
                    val thumbW = (slotW - 6.dp).coerceAtLeast(56.dp)
                    val targetX = slotW * selectedIdx + (slotW - thumbW) / 2
                    val animX = animateDpAsState(
                        targetValue = targetX,
                        animationSpec = tween(durationMillis = 460, easing = FastOutSlowInEasing),
                        label = ""tabThumb""
                    )
                    Box(
                        modifier = Modifier
                            .offset(x = animX.value)
                            .width(thumbW)
                            .height(52.dp)
                            .clip(RoundedCornerShape(26.dp))
                            .background(thumb)
                            .align(Alignment.CenterStart)
                    )
                    Row(
                        modifier = Modifier.width(clusterW),
                        horizontalArrangement = Arrangement.Start
                    ) {
                        items.forEach { item ->
                            val name = when (item) {
                                is Map<*, *> -> ssAsString(item[TalkDSLSymbol(""name"")] ?: item[""name""] ?: """")
                                else -> ssAsString(item)
                            }
                            val selected = name == selectedName
                            val iconTint = if (selected) selectedColor else labelColor
                            Column(
                                modifier = Modifier
                                    .width(slotW)
                                    .clickable { if (onSelect != null) ssCallBlock(onSelect, item) }
                                    .padding(vertical = 6.dp),
                                horizontalAlignment = Alignment.CenterHorizontally
                            ) {
                                val dotColor = when (item) {
                                    is Map<*, *> -> parseComposeColor(ssColor(item[TalkDSLSymbol(""color"")] ?: item[""color""] ?: item[TalkDSLSymbol(""hex"")] ?: item[""hex""]))
                                    else -> null
                                } ?: iconTint
                                Box(
                                    modifier = Modifier
                                        .padding(top = 4.dp, bottom = 4.dp)
                                        .size(12.dp)
                                        .clip(CircleShape)
                                        .background(if (selected) selectedColor else dotColor.copy(alpha = 0.7f))
                                )
                                Text(name, color = if (selected) selectedColor else labelColor, fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                            }
                        }
                    }
                }
            }
        }
        ""Video"" -> {
            // HOST_PARITY: VideoPlayback — MAUI Video → android.widget.VideoView + MediaController (platform player).
            val source = node.stringProp(""source"", """").trim()
            val autoPlay = node.prop(""autoPlay"") == null || node.boolProp(""autoPlay"")
            val controls = node.prop(""transportControls"") == null || node.boolProp(""transportControls"")
            val looping = node.boolProp(""isLooping"")
            val playState = node.stringProp(""playState"", """").trimStart('#').lowercase()
            val held = playState == ""pause"" || playState == ""paused"" || playState == ""stop"" || playState == ""stopped""
            val videoCtx = LocalContext.current
            val videoPath = remember(source) {
                when {
                    source.isEmpty() -> null
                    source.contains(""://"") -> source
                    else -> try {
                        val out = java.io.File(videoCtx.cacheDir, source.substringAfterLast('/'))
                        if (!out.exists()) videoCtx.assets.open(source).use { input -> out.outputStream().use { input.copyTo(it) } }
                        out.absolutePath
                    } catch (e: Exception) {
                        null
                    }
                }
            }
            val lastPlayState = remember { arrayOf("""") }
            // HOST_PARITY: VideoTransport — status / position / duration back into MVU; seekTo: seeks.
            val onStatus = node.prop(""onStatusChanged"")
            val onPosition = node.prop(""onPositionChanged"")
            val onDuration = node.prop(""onDurationChanged"")
            val seekTo = node.doubleProp(""seekTo"", -1.0)
            val lastSeek = remember { doubleArrayOf(-1.0) }
            val videoRef = remember { arrayOfNulls<android.widget.VideoView>(1) }
            val prepared = remember(videoPath) { booleanArrayOf(false) }
            if (onStatus != null || onPosition != null || onDuration != null) {
                LaunchedEffect(videoPath) {
                    var lastStatus = """"
                    var lastSecond = -1
                    var lastDuration = -1
                    while (true) {
                        val v = videoRef[0]
                        if (v != null) {
                            val status = if (!prepared[0]) ""notReady"" else if (v.isPlaying) ""playing"" else ""paused""
                            if (status != lastStatus) {
                                lastStatus = status
                                if (onStatus != null) { ssCallBlock(onStatus, TalkDSLSymbol(status)); onChanged() }
                            }
                            if (prepared[0]) {
                                val d = v.duration / 1000
                                if (d >= 0 && d != lastDuration) {
                                    lastDuration = d
                                    if (onDuration != null) { ssCallBlock(onDuration, d.toDouble()); onChanged() }
                                }
                                val sec = v.currentPosition / 1000
                                if (sec != lastSecond) {
                                    lastSecond = sec
                                    if (onPosition != null) { ssCallBlock(onPosition, sec.toDouble()); onChanged() }
                                }
                            }
                        }
                        kotlinx.coroutines.delay(500)
                    }
                }
            }
            AndroidView(
                modifier = Modifier
                    .fillMaxSize()
                    .defaultMinSize(minHeight = 200.dp)
                    .then(node.boxSize())
                    .background(Color.Black),
                factory = { ctx -> android.widget.VideoView(ctx).also { videoRef[0] = it } },
                update = { view ->
                    val key = videoPath ?: """"
                    if (view.tag != key) {
                        view.tag = key
                        view.setMediaController(
                            if (controls) android.widget.MediaController(view.context).also { it.setAnchorView(view) } else null
                        )
                        if (videoPath != null) {
                            view.setOnPreparedListener { mp ->
                                prepared[0] = true
                                mp.isLooping = looping
                                if (autoPlay && !held) view.start()
                            }
                            if (videoPath.contains(""://"")) view.setVideoURI(android.net.Uri.parse(videoPath))
                            else view.setVideoPath(videoPath)
                        }
                    }
                    if (playState.isNotEmpty() && playState != lastPlayState[0]) {
                        lastPlayState[0] = playState
                        when (playState) {
                            ""play"", ""playing"" -> view.start()
                            ""pause"", ""paused"" -> view.pause()
                            ""stop"", ""stopped"" -> { view.pause(); view.seekTo(0) }
                        }
                    }
                    if (seekTo >= 0 && seekTo != lastSeek[0]) {
                        lastSeek[0] = seekTo
                        view.seekTo((seekTo * 1000).toInt())
                    }
                },
                onRelease = { view -> view.stopPlayback() }
            )
        }
        ""WebView"" -> {
            // HOST_PARITY: WebViewSource & WebViewLocalAssetWasm — MAUI WebView / BlazorWebView (android.webkit.WebView).
            val rawSource = node.stringProp(""source"", ""about:blank"").trim()
            val isInlineHtml = rawSource.startsWith(""<"")
            val targetUrl = when {
                isInlineHtml -> ""inline:$rawSource""
                rawSource.startsWith(""asset://"", ignoreCase = true) -> {
                    val rest = rawSource.substring(8).trimStart('/')
                    val slash = rest.indexOf('/')
                    val bucket = if (slash >= 0) rest.substring(0, slash) else rest
                    val rawPath = if (slash >= 0) rest.substring(slash + 1) else """"
                    val routePath = if (rawPath.equals(""index.html"", ignoreCase = true)) """" else rawPath
                    ""https://${bucket}.appassets.talkdsl.local/$routePath""
                }
                rawSource.isEmpty() -> ""about:blank""
                else -> rawSource
            }
            AndroidView(
                modifier = Modifier.fillMaxSize().then(node.boxSize()),
                factory = { context ->
                    android.webkit.WebView(context).apply {
                        layoutParams = android.view.ViewGroup.LayoutParams(
                            android.view.ViewGroup.LayoutParams.MATCH_PARENT,
                            android.view.ViewGroup.LayoutParams.MATCH_PARENT
                        )
                        settings.javaScriptEnabled = true
                        settings.domStorageEnabled = true
                        settings.setGeolocationEnabled(false)
                        webChromeClient = object : android.webkit.WebChromeClient() {
                            override fun onConsoleMessage(msg: android.webkit.ConsoleMessage): Boolean {
                                if (msg.messageLevel() == android.webkit.ConsoleMessage.MessageLevel.ERROR) {
                                    android.util.Log.e(""TalkDSLWebView"", ""${msg.sourceId()}:${msg.lineNumber()} ${msg.message()}"")
                                }
                                return super.onConsoleMessage(msg)
                            }
                        }
                        webViewClient = object : android.webkit.WebViewClient() {
                            override fun shouldInterceptRequest(
                                view: android.webkit.WebView,
                                request: android.webkit.WebResourceRequest
                            ): android.webkit.WebResourceResponse? {
                                val reqHost = request.url.host ?: return super.shouldInterceptRequest(view, request)
                                if (!reqHost.endsWith("".appassets.talkdsl.local"", ignoreCase = true)) {
                                    return super.shouldInterceptRequest(view, request)
                                }
                                val bucket = reqHost.removeSuffix("".appassets.talkdsl.local"")
                                val cleanPath = (request.url.path ?: ""/"").trimStart('/').ifEmpty { ""index.html"" }
                                return talkdslOpenLocalWebAsset(context, bucket, cleanPath)
                            }
                        }
                        tag = targetUrl
                        if (isInlineHtml) {
                            loadDataWithBaseURL(""https://talkdsl.local/"", rawSource, ""text/html"", ""UTF-8"", null)
                        } else {
                            loadUrl(targetUrl)
                        }
                    }
                },
                update = { view ->
                    if (view.tag != targetUrl) {
                        view.tag = targetUrl
                        if (isInlineHtml) {
                            view.loadDataWithBaseURL(""https://talkdsl.local/"", rawSource, ""text/html"", ""UTF-8"", null)
                        } else if (targetUrl.isNotEmpty()) {
                            view.loadUrl(targetUrl)
                        }
                    }
                }
            )
        }
        ""Slider"" -> {
            // HOST_PARITY: SliderAccentTrack — MAUI MinimumTrackColor / ThumbColor / MaximumTrackColor.
            val min = node.doubleProp(""min"", 0.0).toFloat()
            val max = node.doubleProp(""max"", 1.0).toFloat().coerceAtLeast(min)
            val value = node.doubleProp(""value"", min.toDouble()).toFloat().coerceIn(min, max)
            val accent = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF512BD4)
            val maxTrack = parseComposeColor(node.colorProp(""backgroundColor""))
                ?: Color(0xFFD5D1E0)
            val onChange = node.prop(""onChange"")
            Slider(
                value = value,
                onValueChange = { next ->
                    if (onChange != null) ssCallBlock(onChange, next.toDouble())
                },
                valueRange = min..max,
                modifier = Modifier.fillMaxWidth().then(node.marginMod()),
                thumb = {
                    Box(
                        modifier = Modifier
                            .size(18.dp)
                            .clip(CircleShape)
                            .background(accent)
                    )
                },
                track = { sliderState ->
                    val frac = if (max > min) ((sliderState.value - min) / (max - min)).coerceIn(0f, 1f) else 0f
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .height(4.dp)
                            .clip(RoundedCornerShape(2.dp))
                            .background(maxTrack)
                    ) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth(frac)
                                .height(4.dp)
                                .background(accent)
                        )
                    }
                },
                colors = SliderDefaults.colors(
                    thumbColor = accent,
                    activeTrackColor = accent,
                    inactiveTrackColor = maxTrack
                )
            )
        }
        ""ProgressBar"" -> {
            // HOST_PARITY: ProgressBarControl
            val min = if (node.prop(""min"") != null) node.doubleProp(""min"", 0.0) else node.doubleProp(""minimum"", 0.0)
            val maxRaw = if (node.prop(""max"") != null) node.doubleProp(""max"", 1.0) else node.doubleProp(""maximum"", 1.0)
            val max = if (maxRaw > min) maxRaw else min + 1.0
            val rawVal = if (node.prop(""progress"") != null) node.doubleProp(""progress"", min) else node.doubleProp(""value"", min)
            val frac = ((rawVal - min) / (max - min)).toFloat().coerceIn(0f, 1f)
            val accent = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF512BD4)
            val h = node.doubleProp(""height"", 8.0).coerceAtLeast(2.0).dp
            LinearProgressIndicator(
                progress = { frac },
                color = accent,
                trackColor = Color(0xFFE3E0EC),
                modifier = Modifier
                    .then(node.marginMod())
                    .fillMaxWidth()
                    .height(h)
                    .clip(RoundedCornerShape(h / 2))
            )
        }
        ""WrapStack"" -> {
            // HOST_PARITY: WrapStackLayout
            val gap = node.doubleProp(""spacing"", 8.0).dp
            val visibleChildren = node.children.filter { child ->
                val vis = child.prop(""visible"")
                vis == null || ssBool(vis)
            }
            Layout(
                content = {
                    visibleChildren.forEach { child -> RenderWidget(child, onChanged) }
                },
                modifier = Modifier
                    .then(node.marginMod())
                    .fillMaxWidth()
                    .then(node.paddingMod())
            ) { measurables, constraints ->
                val gapPx = gap.roundToPx().coerceAtLeast(0)
                val maxW = if (constraints.hasBoundedWidth) constraints.maxWidth else Int.MAX_VALUE
                val childConstraints = Constraints(0, maxW, 0, if (constraints.hasBoundedHeight) constraints.maxHeight else Int.MAX_VALUE)
                val placeables = measurables.map { it.measure(childConstraints) }
                val rows = mutableListOf<MutableList<androidx.compose.ui.layout.Placeable>>()
                val rowHeights = mutableListOf<Int>()
                var curRow = mutableListOf<androidx.compose.ui.layout.Placeable>()
                var curW = 0
                var curH = 0
                placeables.forEach { p ->
                    val needed = if (curRow.isEmpty()) p.width else curW + gapPx + p.width
                    if (curRow.isNotEmpty() && needed > maxW) {
                        rows.add(curRow)
                        rowHeights.add(curH)
                        curRow = mutableListOf(p)
                        curW = p.width
                        curH = p.height
                    } else {
                        curRow.add(p)
                        curW = needed
                        if (p.height > curH) curH = p.height
                    }
                }
                if (curRow.isNotEmpty()) {
                    rows.add(curRow)
                    rowHeights.add(curH)
                }
                val totalH = rowHeights.sum() + gapPx * (rows.size - 1).coerceAtLeast(0)
                val layoutW = if (constraints.hasBoundedWidth) constraints.maxWidth else (rows.maxOfOrNull { r -> r.sumOf { it.width } + gapPx * (r.size - 1).coerceAtLeast(0) } ?: 0)
                layout(layoutW, totalH.coerceAtLeast(constraints.minHeight)) {
                    var y = 0
                    rows.forEachIndexed { idx, row ->
                        val rh = rowHeights[idx]
                        val rowW = row.sumOf { it.width } + gapPx * (row.size - 1).coerceAtLeast(0)
                        var x = ((layoutW - rowW) / 2).coerceAtLeast(0)
                        row.forEach { p ->
                            p.placeRelative(x, y)
                            x += p.width + gapPx
                        }
                        y += rh + gapPx
                    }
                }
            }
        }
        ""Path"" -> {
            val data = node.stringProp(""data"", """")
            val explicitFill = parseComposeColor(node.colorProp(""fill"") ?: node.colorProp(""backgroundColor""))
            val strokeColor = parseComposeColor(node.colorProp(""stroke"") ?: node.colorProp(""borderColor""))
            val strokeThick = node.doubleProp(""strokeThickness"", if (strokeColor != null) 2.0 else 0.0)
            val fill = explicitFill ?: if (strokeColor == null) Color(0xFFFFFDF6) else null
            val hasW = node.prop(""width"") != null
            val w = node.doubleProp(""width"", 140.0)
            val h = node.doubleProp(""height"", 10.0)
            val pathMod = if (hasW) Modifier.width(w.dp).height(h.dp) else Modifier.fillMaxWidth().height(h.dp)
            androidx.compose.foundation.Canvas(
                modifier = pathMod.then(node.marginMod())
            ) {
                if (data.isNotEmpty()) {
                    val parsed = androidx.compose.ui.graphics.vector.PathParser()
                        .parsePathString(data)
                        .toPath()
                    val b = parsed.getBounds()
                    if (b.width > 0f && b.height > 0f) {
                        val strokePad = if (strokeColor != null) strokeThick.dp.toPx() else 0f
                        val availW = (size.width - strokePad * 2f).coerceAtLeast(1f)
                        val availH = (size.height - strokePad * 2f).coerceAtLeast(1f)
                        val sx = availW / b.width
                        val sy = availH / b.height
                        val uniform = hasW
                        val scaleX = if (uniform) minOf(sx, sy) else sx
                        val scaleY = if (uniform) minOf(sx, sy) else sy
                        val drawW = b.width * scaleX
                        val drawH = b.height * scaleY
                        val offX = (size.width - drawW) / 2f
                        val offY = (size.height - drawH) / 2f
                        translate(left = offX, top = offY) {
                            scale(scaleX, scaleY, pivot = androidx.compose.ui.geometry.Offset.Zero) {
                                translate(left = -b.left, top = -b.top) {
                                    if (fill != null) {
                                        drawPath(parsed, fill)
                                    }
                                    if (strokeColor != null && strokeThick > 0.0) {
                                        val avgScale = ((scaleX + scaleY) / 2f).coerceAtLeast(0.01f)
                                        drawPath(
                                            parsed,
                                            strokeColor,
                                            style = Stroke(
                                                width = strokeThick.dp.toPx() / avgScale,
                                                join = StrokeJoin.Miter
                                            )
                                        )
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        else -> {
            // Unknown widgets still paint children so pages aren't blank (e.g. future containers).
            if (node.children.isNotEmpty()) {
                Column(modifier = Modifier.fillMaxWidth()) {
                    node.children.forEach { child -> RenderWidget(child, onChanged) }
                }
            } else {
                Text(""[${node.kind}]"", color = Color.Gray)
            }
        }
    }
}

private enum class BugTileStatus { Hidden, Flagged, Exposed }

private data class BugTileState(
    var status: BugTileStatus = BugTileStatus.Hidden,
    var isBug: Boolean = false,
    var surrounding: Int = 0
)

@Composable
fun TalkDSLBugBoard(node: TalkDSLWidget, onChanged: () -> Unit) {
    val rows = node.doubleProp(""rows"", 9.0).toInt().coerceAtLeast(1)
    val cols = node.doubleProp(""cols"", 9.0).toInt().coerceAtLeast(1)
    val bugs = node.doubleProp(""bugs"", 10.0).toInt().coerceAtLeast(0)
    val boardKey = ssAsString(node.prop(""boardKey"") ?: ""board"")
    val generation = ssInt(ssAsString(node.prop(""boardGeneration"") ?: 0))
    val heightDp = node.doubleProp(""height"", 360.0).dp
    val onFlagged = node.prop(""onFlagged"")
    val onStarted = node.prop(""onStarted"")
    val onEnded = node.prop(""onEnded"")

    var tiles by remember(boardKey, generation, rows, cols) {
        mutableStateOf(Array(rows) { Array(cols) { BugTileState() } })
    }
    var started by remember(boardKey, generation) { mutableStateOf(false) }
    var initialized by remember(boardKey, generation) { mutableStateOf(false) }
    var ended by remember(boardKey, generation) { mutableStateOf(false) }

    // Only clear on a real generation bump (Play again) — NOT on every BugBoard remount,
    // which was wiping pending Cmd animate: / retention and leaving chrome at scale 0.
    var prevGeneration by remember(boardKey) { mutableStateOf(generation) }
    LaunchedEffect(generation) {
        if (generation != prevGeneration) {
            TalkDSLAnimRetention.clearEndGame()
            prevGeneration = generation
        }
    }

    fun fireFlagged() {
        var count = 0
        for (r in 0 until rows) for (c in 0 until cols)
            if (tiles[r][c].status == BugTileStatus.Flagged) count++
        if (onFlagged != null) {
            ssCallBlock(onFlagged, count)
            onChanged()
        }
    }

    fun endGame(won: Boolean) {
        if (ended) return
        ended = true
        if (onEnded != null) {
            ssCallBlock(onEnded, won)
            onChanged()
        }
    }

    fun ensureStarted() {
        if (started) return
        started = true
        if (onStarted != null) {
            ssCallBlock(onStarted)
            onChanged()
        }
    }

    fun neighbors(r: Int, c: Int, action: (Int, Int) -> Unit) {
        for (nr in (r - 1).coerceAtLeast(0)..(r + 1).coerceAtMost(rows - 1)) {
            for (nc in (c - 1).coerceAtLeast(0)..(c + 1).coerceAtMost(cols - 1)) {
                if (nr == r && nc == c) continue
                action(nr, nc)
            }
        }
    }

    fun defineBoard(safeR: Int, safeC: Int) {
        var placed = 0
        var guard = 0
        while (placed < bugs && guard++ < bugs * 200) {
            val r = Random.nextInt(rows)
            val c = Random.nextInt(cols)
            if (tiles[r][c].isBug) continue
            if (r in (safeR - 1)..(safeR + 1) && c in (safeC - 1)..(safeC + 1)) continue
            tiles[r][c].isBug = true
            neighbors(r, c) { nr, nc -> tiles[nr][nc].surrounding++ }
            placed++
        }
    }

    fun checkWin() {
        var hasWon = true
        for (r in 0 until rows) for (c in 0 until cols) {
            val t = tiles[r][c]
            if (t.isBug && t.status != BugTileStatus.Flagged) hasWon = false
            if (!t.isBug && t.status != BugTileStatus.Exposed) hasWon = false
        }
        if (hasWon) endGame(true)
    }

    fun snapshot() {
        tiles = tiles.map { row -> row.map { it.copy() }.toTypedArray() }.toTypedArray()
    }

    fun exposeAt(startR: Int, startC: Int) {
        if (ended) return
        val start = tiles[startR][startC]
        if (start.status == BugTileStatus.Exposed) return
        ensureStarted()
        if (!initialized) {
            defineBoard(startR, startC)
            initialized = true
        }
        val stack = ArrayDeque<Pair<Int, Int>>()
        stack.add(startR to startC)
        while (stack.isNotEmpty()) {
            val (r, c) = stack.removeLast()
            val tile = tiles[r][c]
            if (tile.status == BugTileStatus.Exposed || tile.status == BugTileStatus.Flagged) continue
            tile.status = BugTileStatus.Exposed
            if (tile.isBug) {
                endGame(false)
                snapshot()
                return
            }
            if (tile.surrounding == 0) {
                neighbors(r, c) { nr, nc ->
                    if (tiles[nr][nc].status == BugTileStatus.Hidden)
                        stack.add(nr to nc)
                }
            }
        }
        fireFlagged()
        checkWin()
        snapshot()
    }

    fun toggleFlag(r: Int, c: Int) {
        if (ended) return
        val tile = tiles[r][c]
        if (tile.status == BugTileStatus.Exposed) return
        tile.status = if (tile.status == BugTileStatus.Hidden) BugTileStatus.Flagged else BugTileStatus.Hidden
        ensureStarted()
        fireFlagged()
        checkWin()
        snapshot()
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .height(heightDp)
            .clip(RoundedCornerShape(13.dp))
            .background(Color(0xFFA9D66E))
            .padding(2.dp)
    ) {
        for (r in 0 until rows) {
            Row(modifier = Modifier.weight(1f).fillMaxWidth()) {
                for (c in 0 until cols) {
                    val tile = tiles[r][c]
                    val label = when (tile.status) {
                        BugTileStatus.Hidden -> """"
                        BugTileStatus.Flagged -> ""🚩""
                        BugTileStatus.Exposed -> when {
                            tile.isBug -> ""🐞""
                            tile.surrounding > 0 -> tile.surrounding.toString()
                            else -> """"
                        }
                    }
                    val bg = when (tile.status) {
                        BugTileStatus.Hidden -> Color(0xFF7CB342)
                        BugTileStatus.Flagged -> Color(0xFF8BC34A)
                        BugTileStatus.Exposed -> if (tile.isBug) Color(0xFFE57373) else Color(0xFFDCEDC8)
                    }
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxHeight()
                            .padding(1.dp)
                            .background(bg, RoundedCornerShape(4.dp))
                            .pointerInput(r, c, ended, generation) {
                                detectTapGestures(
                                    onTap = { if (!ended) toggleFlag(r, c) },
                                    onDoubleTap = { if (!ended) exposeAt(r, c) }
                                )
                            },
                        contentAlignment = Alignment.Center
                    ) {
                        if (label.isNotEmpty()) {
                            Text(label, fontSize = 14.sp, color = Color(0xFF1E3518))
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun TalkDSLLifeBoard(node: TalkDSLWidget, onChanged: () -> Unit) {
    val boardKey = ssAsString(node.prop(""boardKey"") ?: ""life"")
    val generation = ssInt(ssAsString(node.prop(""boardGeneration"") ?: 0))
    val isRunning = node.boolProp(""isRunning"")
    val tickMs = node.doubleProp(""tickMs"", 250.0).toLong().coerceAtLeast(50L)
    val heightDp = node.doubleProp(""height"", 360.0).dp
    val live = parseComposeColor(node.colorProp(""liveColor"")) ?: Color(0xFF1F8A4C)
    val dead = parseComposeColor(node.colorProp(""deadColor"")) ?: Color(0xFFE9F1DF)
    val onStopped = node.prop(""onStopped"")
    val cols = 12
    val rows = 12

    var alive by remember(boardKey, generation) {
        mutableStateOf(setOf<Pair<Int, Int>>())
    }

    fun neighbors(x: Int, y: Int): Int {
        var count = 0
        for (xi in (x - 1)..(x + 1)) for (yi in (y - 1)..(y + 1)) {
            if (xi in 0 until cols && yi in 0 until rows && (xi to yi) in alive) count++
        }
        return count
    }

    fun tickOnce(): Boolean {
        val next = mutableSetOf<Pair<Int, Int>>()
        for (x in 0 until cols) for (y in 0 until rows) {
            val count = neighbors(x, y)
            val on = (x to y) in alive
            if (count == 3 || (count == 4 && on)) next.add(x to y)
        }
        alive = next
        return next.isNotEmpty()
    }

    LaunchedEffect(boardKey, generation, isRunning, tickMs) {
        if (!isRunning) return@LaunchedEffect
        while (true) {
            delay(tickMs)
            val left = tickOnce()
            if (!left) {
                if (onStopped != null) {
                    ssCallBlock(onStopped)
                    onChanged()
                }
                break
            }
        }
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .height(heightDp)
    ) {
        for (y in 0 until rows) {
            Row(modifier = Modifier.weight(1f).fillMaxWidth()) {
                for (x in 0 until cols) {
                    val on = (x to y) in alive
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxHeight()
                            .padding(1.dp)
                            .background(if (on) live else dead, RoundedCornerShape(4.dp))
                            .clickable {
                                alive = if (on) alive - (x to y) else alive + (x to y)
                            }
                    )
                }
            }
        }
    }
}

@Composable
fun TalkDSLFlyout(node: TalkDSLWidget, onChanged: () -> Unit) {
    val isOpen = node.boolProp(""isOpen"")
    val paneWidth = node.doubleProp(""paneWidth"", 250.0).dp
    val pane = node.children.getOrNull(0)
    val detail = node.children.getOrNull(1)
    val onDismiss = node.prop(""onDismiss"")
    val drawerState = rememberDrawerState(initialValue = DrawerValue.Closed)
    // Honor a close only after the drawer has actually reached Open.
    var opened by remember { mutableStateOf(false) }
    // Swipes stay off until open() finishes. While they are on, a finger that
    // starts on the icon and moves a few pixels is the drawer drag: the tap is
    // cancelled and a short drag snaps shut, so the menu never appears.
    var gestures by remember { mutableStateOf(false) }

    LaunchedEffect(isOpen) {
        if (isOpen) {
            opened = false
            gestures = false
            drawerState.animateTo(DrawerValue.Open, tween(320))
            opened = drawerState.currentValue == DrawerValue.Open
            gestures = opened
        } else {
            opened = false
            gestures = false
            if (drawerState.currentValue != DrawerValue.Closed) {
                drawerState.animateTo(DrawerValue.Closed, tween(320))
            }
        }
    }
    LaunchedEffect(drawerState.currentValue) {
        if (opened && isOpen && drawerState.currentValue == DrawerValue.Closed) {
            opened = false
            if (onDismiss != null) {
                ssCallBlock(onDismiss)
                onChanged()
            }
        }
    }

    ModalNavigationDrawer(
        drawerState = drawerState,
        gesturesEnabled = gestures,
        drawerContent = {
            ModalDrawerSheet(modifier = Modifier.width(paneWidth).fillMaxHeight()) {
                // A bounded height lets equalChildren give the menu its share.
                // verticalScroll here made that middle row 0 tall, so the pane
                // showed a header and no items.
                Box(modifier = Modifier.fillMaxSize()) {
                    if (pane != null && pane.kind.isNotEmpty()) RenderWidget(pane, onChanged)
                }
            }
        }
    ) {
        Box(modifier = Modifier.fillMaxSize().background(Color.White)) {
            if (detail != null && detail.kind.isNotEmpty()) RenderWidget(detail, onChanged)
        }
    }
}

@Composable
private fun TalkDSLDoughnutChart(node: TalkDSLWidget) {
    val heightDp = node.doubleProp(""height"", 200.0).dp
    val labelColor = if (TalkDSLTheme.isDark) android.graphics.Color.parseColor(""#C3C3C3"")
        else android.graphics.Color.parseColor(""#0D0D0D"")
    val slices = doughnutSlices(node.prop(""slices""))
    Box(
        modifier = Modifier
            .fillMaxWidth()
            .height(heightDp)
            .then(node.marginMod())
    ) {
        Canvas(modifier = Modifier.fillMaxSize()) {
            val total = slices.sumOf { it.second.toDouble() }.toFloat()
            if (total <= 0f) return@Canvas
            val outer = minOf(size.width, size.height) * 0.30f
            val thickness = outer * 0.32f
            val radius = outer - thickness / 2f
            val topLeft = Offset(center.x - radius, center.y - radius)
            val arc = Size(radius * 2f, radius * 2f)
            var start = 0f
            val paint = android.graphics.Paint().apply {
                isAntiAlias = true
                textSize = 14.sp.toPx()
                color = labelColor
            }
            slices.forEach { (title, value, color) ->
                val sweep = (value / total) * 360f
                drawArc(
                    color = color,
                    startAngle = start,
                    sweepAngle = sweep.coerceAtMost(359.9f),
                    useCenter = false,
                    topLeft = topLeft,
                    size = arc,
                    style = Stroke(width = thickness, cap = StrokeCap.Butt)
                )
                val mid = Math.toRadians((start + sweep / 2f).toDouble())
                val edgeX = center.x + (radius + thickness / 2f) * kotlin.math.cos(mid).toFloat()
                val edgeY = center.y + (radius + thickness / 2f) * kotlin.math.sin(mid).toFloat()
                val right = kotlin.math.cos(mid) >= 0
                val endX = if (right) edgeX + 28.dp.toPx() else edgeX - 28.dp.toPx()
                drawLine(color = color, start = Offset(edgeX, edgeY), end = Offset(endX, edgeY), strokeWidth = 3.dp.toPx())
                val count = if (kotlin.math.abs(value - value.toInt()) < 0.001f) value.toInt().toString() else value.toString()
                val text = ""$title: $count""
                val textWidth = paint.measureText(text)
                val textX = if (right) endX + 8.dp.toPx() else endX - 8.dp.toPx() - textWidth
                drawContext.canvas.nativeCanvas.drawText(text, textX, edgeY + paint.textSize * 0.35f, paint)
                start += sweep
            }
        }
    }
}

/** Unwrap nested HorizontalStack from animalCards so pager indexes cards. */
private fun flattenCarouselPages(node: TalkDSLWidget): List<TalkDSLWidget> {
    var pages = node.children.toList()
    while (pages.size == 1) {
        val only = pages[0]
        if (only.kind == ""HorizontalStack"" || only.kind == ""VerticalStack"" || only.kind == ""Row"")
            pages = only.children.toList()
        else break
    }
    return pages
}

private fun doughnutSlices(raw: Any?): List<Triple<String, Float, Color>> {
    val list = raw as? List<*> ?: return emptyList()
    val slices = mutableListOf<Triple<String, Float, Color>>()
    for (item in list) {
        val map = item as? Map<*, *> ?: continue
        val title = ssAsString(map[""title""] ?: map[""Title""]).trim().removePrefix(""#"")
        val value = ssDouble(map[""value""] ?: map[""count""] ?: map[""Value""]).toFloat()
        if (title.isEmpty() || value <= 0f) continue
        val color = parseComposeColor(ssColor(map[""color""] ?: map[""Color""])) ?: Color(0xFF512BD4)
        slices.add(Triple(title, value, color))
    }
    return slices
}

@Composable
private fun TalkDSLRadialGaugeChart(node: TalkDSLWidget) {
    // HOST_PARITY: RadialGaugeChart
    val minV = node.doubleProp(""minimum"", 60.0)
    val maxV = maxOf(node.doubleProp(""maximum"", 90.0), minV + 1.0)
    val current = node.doubleProp(""current"", 71.0)
    val desired = node.doubleProp(""desired"", 76.0)
    val unit = node.stringProp(""unit"", ""°"")
    Canvas(modifier = Modifier.fillMaxWidth().heightIn(min = 88.dp).fillMaxHeight().then(node.marginMod())) {
        val range = (maxV - minV).toFloat()
        fun sweep(value: Double) = (180.0 * ((value - minV) / (maxV - minV)).coerceIn(0.0, 1.0)).toFloat()
        val scale = size.width / 465f
        val stroke = maxOf(4f, scale * 28f)
        val radius = maxOf(18f, size.width / 2f - 4f * stroke)
        val cx = size.width / 2f
        val cy = size.height / 2f + radius / 3.7f
        val fontSize = maxOf(9f, 24f * scale)
        val captionMargin = 12f
        val topLeft = Offset(cx - radius, cy - radius)
        val arcSize = Size(radius * 2f, radius * 2f)
        fun arc(sweepDeg: Float, color: Color) {
            if (sweepDeg <= 0.2f) return
            drawArc(color = color, startAngle = 180f, sweepAngle = sweepDeg, useCenter = false, topLeft = topLeft, size = arcSize, style = Stroke(width = stroke, cap = StrokeCap.Round))
        }
        arc(180f, Color(0xFFD4D4D4))
        if (desired >= current) {
            arc(sweep(desired), Color(0xFF378D93))
            arc(sweep(current), Color(0xFF174A51))
        } else {
            arc(sweep(current), Color(0xFF174A51))
            arc(sweep(desired), Color(0xFF378D93))
        }
        val paint = android.graphics.Paint().apply { isAntiAlias = true; textAlign = android.graphics.Paint.Align.CENTER; textSize = fontSize; isFakeBoldText = true }
        fun label(text: String, color: Int, x: Float, y: Float) {
            paint.color = color
            drawContext.canvas.nativeCanvas.drawText(text, x, y, paint)
        }
        label(""${minV.toInt()}$unit"", 0xFF000000.toInt(), cx - radius - stroke - captionMargin, cy)
        label(""${((minV + maxV) / 2.0).toInt()}$unit"", 0xFF000000.toInt(), cx, cy - radius - stroke - 2f * scale)
        label(""${maxV.toInt()}$unit"", 0xFF000000.toInt(), cx + radius + stroke + captionMargin, cy)
        label(""Current: ${current.toInt()}$unit"", 0xFF174A51.toInt(), cx, cy - radius * 1.8f / 4f)
        label(""Desired: ${desired.toInt()}$unit"", 0xFF378D93.toInt(), cx, cy - radius * 0.9f / 4f)
    }
}

@Composable
private fun TalkDSLBarGaugeChart(node: TalkDSLWidget) {
    // HOST_PARITY: BarGaugeChart
    val minV = node.doubleProp(""minimum"", 0.0)
    val maxV = maxOf(node.doubleProp(""maximum"", 100.0), minV + 1.0)
    val current = node.doubleProp(""current"", 80.0)
    val unit = node.stringProp(""unit"", ""%"")
    Canvas(modifier = Modifier.fillMaxWidth().heightIn(min = 56.dp).fillMaxHeight().then(node.marginMod())) {
        val pct = ((current - minV) / (maxV - minV)).coerceIn(0.0, 1.0).toFloat()
        val scale = size.width / 465f
        val stroke = maxOf(4f, scale * 21f)
        val y = size.height / 2f - stroke + 16f
        drawLine(Color(0xFFD4D4D4), Offset(0f, y), Offset(size.width, y), strokeWidth = stroke, cap = StrokeCap.Round)
        if (pct > 0f) drawLine(Color(0xFF174A51), Offset(0f, y), Offset(size.width * pct, y), strokeWidth = stroke, cap = StrokeCap.Round)
        val paint = android.graphics.Paint().apply { isAntiAlias = true; textAlign = android.graphics.Paint.Align.CENTER; textSize = maxOf(9f, 16f * scale); isFakeBoldText = true; color = 0xFF283748.toInt() }
        drawContext.canvas.nativeCanvas.drawText(""${current.toInt()}$unit"", size.width / 2f + stroke - 12f, size.height / 2f + 16f, paint)
    }
}

private fun TalkDSLWidget.boxSize(): Modifier {
    var m: Modifier = Modifier
    if (prop(""width"") != null) m = m.width(doubleProp(""width"").dp)
    if (prop(""height"") != null) m = m.height(doubleProp(""height"").dp)
    val minW = if (prop(""minWidth"") != null) doubleProp(""minWidth"").dp else Dp.Unspecified
    val minH = if (prop(""minHeight"") != null) doubleProp(""minHeight"").dp else Dp.Unspecified
    if (minW != Dp.Unspecified || minH != Dp.Unspecified) {
        m = m.defaultMinSize(minWidth = minW, minHeight = minH)
    }
    return m
}

/**
 * MAUI CornerRadius / RoundRectangle: uniform number or TL,TR,BL,BR list.
 * Compose RoundedCornerShape uses topStart, topEnd, bottomEnd, bottomStart (LTR = TL,TR,BR,BL).
 */
private fun TalkDSLWidget.cornerShape(defaultRadius: Double = 0.0): RoundedCornerShape {
    val raw = prop(""cornerRadius"") ?: return RoundedCornerShape(defaultRadius.dp)
    val text = ssAsString(raw).trim().trim('\'')
    val parts = text.split(',', ' ').mapNotNull { it.trim().toFloatOrNull() }
    return when {
        parts.size >= 4 -> RoundedCornerShape(
            topStart = parts[0].dp,
            topEnd = parts[1].dp,
            bottomEnd = parts[3].dp,
            bottomStart = parts[2].dp
        )
        parts.size == 1 -> RoundedCornerShape(parts[0].dp)
        else -> RoundedCornerShape(defaultRadius.dp)
    }
}

/** MAUI / Avalonia margin: number or 'left,top,right,bottom' / 'h,v'. Negative edges use offset() because Compose padding throws on < 0. */
private fun TalkDSLWidget.marginMod(): Modifier {
    val raw = prop(""margin"") ?: return Modifier
    val parts = ssAsString(raw).split(',').mapNotNull { it.trim().toFloatOrNull() }
    val (l, t, r, b) = when (parts.size) {
        1 -> listOf(parts[0], parts[0], parts[0], parts[0])
        2 -> listOf(parts[0], parts[1], parts[0], parts[1])
        4 -> listOf(parts[0], parts[1], parts[2], parts[3])
        else -> return Modifier
    }
    var m: Modifier = Modifier
    val pl = l.coerceAtLeast(0f)
    val pt = t.coerceAtLeast(0f)
    val pr = r.coerceAtLeast(0f)
    val pb = b.coerceAtLeast(0f)
    if (pl > 0f || pt > 0f || pr > 0f || pb > 0f) {
        m = m.padding(start = pl.dp, top = pt.dp, end = pr.dp, bottom = pb.dp)
    }
    val ox = (if (l < 0f) l else 0f) - (if (r < 0f) r else 0f)
    val oy = (if (t < 0f) t else 0f) - (if (b < 0f) b else 0f)
    if (ox != 0f || oy != 0f) {
        m = m.offset(x = ox.dp, y = oy.dp)
    }
    return m
}

/** Negative horizontal margin (e.g. '-20,0' on carousels) bleeds full-width past parent page padding. */
private fun TalkDSLWidget.horizontalBleedMod(): Modifier {
    val raw = prop(""margin"") ?: return Modifier
    val parts = ssAsString(raw).split(',').mapNotNull { it.trim().toFloatOrNull() }
    val (l, r) = when (parts.size) {
        1 -> Pair(parts[0], parts[0])
        2 -> Pair(parts[0], parts[0])
        4 -> Pair(parts[0], parts[2])
        else -> return Modifier
    }
    val bleedL = if (l < 0f) -l else 0f
    val bleedR = if (r < 0f) -r else 0f
    if (bleedL <= 0f && bleedR <= 0f) return Modifier
    return Modifier.layout { measurable, constraints ->
        val lPx = bleedL.dp.roundToPx()
        val rPx = bleedR.dp.roundToPx()
        val extra = lPx + rPx
        val expanded = if (constraints.hasBoundedWidth) {
            constraints.copy(
                minWidth = (constraints.minWidth + extra).coerceAtLeast(0),
                maxWidth = (constraints.maxWidth + extra).coerceAtLeast(0)
            )
        } else constraints
        val placeable = measurable.measure(expanded)
        layout((placeable.width - extra).coerceAtLeast(0), placeable.height) {
            placeable.place(-lPx, 0)
        }
    }
}

/** Same shape as marginMod — HorizontalStack / ribbon padding often uses 'h,v'. */
private fun TalkDSLWidget.paddingMod(): Modifier {
    val raw = prop(""padding"") ?: return Modifier
    val parts = ssAsString(raw).split(',').mapNotNull { it.trim().toFloatOrNull() }
    return when (parts.size) {
        1 -> Modifier.padding(parts[0].coerceAtLeast(0f).dp)
        2 -> Modifier.padding(horizontal = parts[0].coerceAtLeast(0f).dp, vertical = parts[1].coerceAtLeast(0f).dp)
        4 -> Modifier.padding(
            start = parts[0].coerceAtLeast(0f).dp,
            top = parts[1].coerceAtLeast(0f).dp,
            end = parts[2].coerceAtLeast(0f).dp,
            bottom = parts[3].coerceAtLeast(0f).dp
        )
        else -> Modifier
    }
}

private fun TalkDSLWidget.paddingValues(default: Float = 0f): PaddingValues {
    val raw = prop(""padding"")
    if (raw == null) return PaddingValues(default.coerceAtLeast(0f).dp)
    val parts = ssAsString(raw).split(',').mapNotNull { it.trim().toFloatOrNull() }
    return when (parts.size) {
        1 -> PaddingValues(parts[0].coerceAtLeast(0f).dp)
        2 -> PaddingValues(horizontal = parts[0].coerceAtLeast(0f).dp, vertical = parts[1].coerceAtLeast(0f).dp)
        4 -> PaddingValues(
            start = parts[0].coerceAtLeast(0f).dp,
            top = parts[1].coerceAtLeast(0f).dp,
            end = parts[2].coerceAtLeast(0f).dp,
            bottom = parts[3].coerceAtLeast(0f).dp
        )
        else -> PaddingValues(default.coerceAtLeast(0f).dp)
    }
}

private fun TalkDSLWidget.dockEdge(): String? {
    val raw = prop(""dock"") ?: return null
    val name = when (raw) {
        is TalkDSLSymbol -> raw.name
        else -> ssAsString(raw).removePrefix(""#"")
    }.lowercase()
    return when (name) {
        ""top"", ""bottom"", ""left"", ""right"" -> name
        else -> null
    }
}

@Composable
fun TalkDSLDock(node: TalkDSLWidget, onChanged: () -> Unit) {
    // equalChildren: true → MAUI Grid * columns (side-by-side equal width).
    if (node.boolProp(""equalChildren"")) {
        val eqGap = node.doubleProp(""spacing"", 5.0).dp
        Row(
            modifier = Modifier.fillMaxWidth().then(node.boxSize()),
            horizontalArrangement = Arrangement.spacedBy(eqGap),
            verticalAlignment = Alignment.CenterVertically
        ) {
            node.children.forEach { child ->
                val kind = child.kind
                val align = when (kind) {
                    ""Label"", ""Image"", ""ImageButton"" -> Alignment.CenterStart
                    else -> Alignment.TopStart
                }
                Box(
                    modifier = Modifier.weight(1f).fillMaxWidth(),
                    contentAlignment = align
                ) {
                    RenderWidget(child, onChanged)
                }
            }
        }
        return
    }
    val lastFill = node.prop(""lastChildFill"")?.let { ssBool(it) } ?: true
    // HOST_PARITY: DockPanelSpacingZero
    // spacing: 0 is an explicit gap. Unset spacing keeps MAUI DockLayout defaults 15 / 10.
    val hasSpacing = node.prop(""spacing"") != null
    val gap = node.doubleProp(""spacing"", 0.0)
    val hGap = (if (node.prop(""horizontalSpacing"") != null) node.doubleProp(""horizontalSpacing"", 0.0) else if (hasSpacing) gap else 15.0).dp
    val vGap = (if (node.prop(""verticalSpacing"") != null) node.doubleProp(""verticalSpacing"", 0.0) else if (hasSpacing) gap else 10.0).dp
    // Nav-bar docks must WRAP height. lastChildFill + parent fillMaxSize used to
    // force the title to Constraints.fixed(fullW, fullH) and eat the ScrollView.
    val fillHeight = node.prop(""height"") != null || node.boolProp(""fillHeight"")
    val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
    val insetHere = fillHeight && LocalTalkDSLStatusInset.current
    val statusTop = if (insetHere)
        WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
    else 0.dp
    Layout(
        // fillHeight docks must take the parent's bounded height (nav + TabBar + ScrollView pages).
        modifier = Modifier
            .fillMaxWidth()
            .then(if (fillHeight) Modifier.fillMaxHeight() else Modifier)
            .then(node.boxSize())
            .background(bg)
            .then(if (insetHere) Modifier.padding(top = statusTop) else Modifier)
            .then(node.paddingMod()),
        content = {
            CompositionLocalProvider(LocalTalkDSLStatusInset provides false) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
    ) { measurables, constraints ->
        val hGapPx = hGap.roundToPx()
        val vGapPx = vGap.roundToPx()
        val maxW = if (constraints.hasBoundedWidth) constraints.maxWidth else constraints.minWidth
        val parentBoundedH = constraints.hasBoundedHeight
        val useFillH = fillHeight && parentBoundedH
        val maxH = when {
            useFillH -> constraints.maxHeight
            parentBoundedH -> constraints.maxHeight
            else -> Constraints.Infinity
        }
        var left = 0
        var top = 0
        var right = maxW.coerceAtLeast(0)
        var bottom = if (maxH == Constraints.Infinity) 0 else maxH.coerceAtLeast(0)
        val positions = ArrayList<Triple<androidx.compose.ui.layout.Placeable, Int, Int>>(measurables.size)
        measurables.forEachIndexed { index, measurable ->
            val child = node.children.getOrNull(index)
            val edge = child?.dockEdge()
            val remainW = (right - left).coerceAtLeast(0)
            val remainH = if (useFillH) (bottom - top).coerceAtLeast(0) else Constraints.Infinity
            val isLast = index == measurables.lastIndex
            val childConstraints = when (edge) {
                ""top"", ""bottom"" -> {
                    val fixedH = child?.prop(""height"")?.let { it.dpSizePx(this) }
                    if (fixedH != null) {
                        Constraints(
                            minWidth = remainW,
                            maxWidth = remainW,
                            minHeight = fixedH,
                            maxHeight = fixedH
                        )
                    } else {
                        Constraints(
                            minWidth = remainW,
                            maxWidth = remainW,
                            minHeight = 0,
                            maxHeight = remainH
                        )
                    }
                }
                ""left"", ""right"" -> {
                    val fixedW = child?.prop(""width"")?.let { it.dpSizePx(this) }
                    val fixedH = child?.prop(""height"")?.let { it.dpSizePx(this) }
                    val intrinsicH = fixedH ?: if (remainH == Constraints.Infinity) Constraints.Infinity else remainH
                    // Use intrinsic width when unset. Center-aligned Labels use
                    // fillMaxWidth, which would otherwise expand to remainW and
                    // leave zero width for the center NAVIGATION STACK title.
                    val w = fixedW
                        ?: measurable.maxIntrinsicWidth(intrinsicH)
                            .coerceIn(0, remainW)
                    Constraints(
                        minWidth = w,
                        maxWidth = w,
                        minHeight = 0,
                        maxHeight = remainH
                    )
                }
                else -> if (isLast && lastFill && useFillH) {
                    Constraints.fixed(remainW, remainH)
                } else if (isLast && lastFill) {
                    val childAlign = child?.stringProp(""alignment"")?.trimStart('#')?.lowercase() ?: """"
                    val packChild = childAlign == ""start"" || childAlign == ""leading"" || childAlign == ""left"" ||
                        childAlign == ""center"" || childAlign == ""middle"" ||
                        childAlign == ""end"" || childAlign == ""trailing"" || childAlign == ""right""
                    // Fill remaining WIDTH unless the child opts into start/center/end packing (e.g. hero badge pill).
                    Constraints(
                        minWidth = if (packChild) 0 else remainW,
                        maxWidth = remainW,
                        minHeight = 0,
                        maxHeight = remainH
                    )
                } else {
                    Constraints(maxWidth = remainW, maxHeight = remainH)
                }
            }
            val placeable = measurable.measure(childConstraints)
            when (edge) {
                ""top"" -> {
                    positions.add(Triple(placeable, left, top))
                    top += placeable.height + vGapPx
                }
                ""bottom"" -> {
                    if (useFillH) {
                        bottom -= placeable.height
                        positions.add(Triple(placeable, left, bottom.coerceAtLeast(top)))
                        bottom -= vGapPx
                    } else {
                        positions.add(Triple(placeable, left, top))
                        top += placeable.height + vGapPx
                    }
                }
                ""left"" -> {
                    positions.add(Triple(placeable, left, top))
                    left += placeable.width + hGapPx
                }
                ""right"" -> {
                    right -= placeable.width
                    positions.add(Triple(placeable, right.coerceAtLeast(left), top))
                    right -= hGapPx
                }
                else -> {
                    positions.add(Triple(placeable, left, top))
                    if (!isLast || !lastFill) top += placeable.height + vGapPx
                }
            }
        }
        val contentH = positions.maxOfOrNull { (p, _, y) -> y + p.height } ?: 0
        val layoutH = when {
            useFillH -> maxH.coerceAtLeast(0)
            else -> contentH.coerceAtLeast(0)
        }
        // Vertically center strip children in the toolbar row.
        val stripH = if (useFillH) layoutH else contentH
        layout(maxW.coerceAtLeast(0), layoutH) {
            positions.forEach { (placeable, x, y) ->
                val dy = if (!useFillH && (y == 0)) ((stripH - placeable.height) / 2).coerceAtLeast(0) else 0
                placeable.placeRelative(x, y + dy)
            }
        }
    }
}

private data class TalkDSLAbsoluteBounds(
    val x: Double,
    val y: Double,
    val w: Double,
    val h: Double,
    val xProp: Boolean,
    val yProp: Boolean,
    val wProp: Boolean,
    val hProp: Boolean
)

private fun parseAbsoluteLayoutBounds(node: TalkDSLWidget?): TalkDSLAbsoluteBounds {
    if (node == null) return TalkDSLAbsoluteBounds(0.0, 0.0, -1.0, -1.0, false, false, false, false)
    val flagsRaw = ssAsString(node.prop(""layoutFlags"") ?: node.prop(""LayoutFlags"") ?: """")
        .trim().trimStart('#').lowercase()
    var xProp = flagsRaw.contains(""all"") || flagsRaw.contains(""positionproportional"") || flagsRaw.contains(""xproportional"")
    var yProp = flagsRaw.contains(""all"") || flagsRaw.contains(""positionproportional"") || flagsRaw.contains(""yproportional"")
    val wProp = flagsRaw.contains(""all"") || flagsRaw.contains(""sizeproportional"") || flagsRaw.contains(""widthproportional"")
    val hProp = flagsRaw.contains(""all"") || flagsRaw.contains(""sizeproportional"") || flagsRaw.contains(""heightproportional"")

    val boundsRaw = ssAsString(node.prop(""layoutBounds"") ?: node.prop(""LayoutBounds"") ?: """")
    val parts = boundsRaw.split(',').map { it.trim() }.filter { it.isNotEmpty() }
    fun coord(raw: String): Double? {
        if (raw.isEmpty() || raw.equals(""AutoSize"", ignoreCase = true) || raw == ""-1"") return null
        return raw.toDoubleOrNull()
    }
    var x = 0.0
    var y = 0.0
    var w = -1.0
    var h = -1.0
    if (parts.size >= 2) {
        val px = coord(parts[0])
        val py = coord(parts[1])
        if (px != null && py != null) {
            x = px
            y = py
            if (parts.size >= 4) {
                coord(parts[2])?.let { w = it }
                coord(parts[3])?.let { h = it }
            }
            if (flagsRaw.isEmpty() && x in 0.0..1.0 && y in 0.0..1.0) {
                xProp = true
                yProp = true
            }
        }
    }
    return TalkDSLAbsoluteBounds(x, y, w, h, xProp, yProp, wProp, hProp)
}

@Composable
fun TalkDSLAbsoluteLayout(node: TalkDSLWidget, onChanged: () -> Unit) {
    // HOST_PARITY: AbsoluteLayout Canvas PositionProportional
    // MAUI AbsoluteLayout → fill host + Canvas/Layout left/top with PositionProportional (host - child).
    val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
    val minH = node.doubleProp(""minHeight"", 220.0).dp
    val hasExplicitH = node.prop(""height"") != null
    val hasExplicitW = node.prop(""width"") != null
    Layout(
        modifier = Modifier
            .then(node.marginMod())
            .then(if (hasExplicitW) Modifier else Modifier.fillMaxWidth())
            .then(if (hasExplicitH) Modifier else Modifier.fillMaxHeight())
            .defaultMinSize(minHeight = minH)
            .then(node.boxSize())
            .clip(RoundedCornerShape(node.doubleProp(""cornerRadius"", 0.0).dp))
            .background(bg)
            .then(node.paddingMod()),
        content = {
            CompositionLocalProvider(
                LocalTalkDSLMeasureWrap provides true,
                LocalTalkDSLOverlayCentered provides true
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
    ) { measurables, constraints ->
        val hostW = if (constraints.hasBoundedWidth) constraints.maxWidth else constraints.minWidth
        val minHPx = minH.roundToPx()
        val hostH = if (constraints.hasBoundedHeight) constraints.maxHeight else minHPx
        val placed = ArrayList<Triple<androidx.compose.ui.layout.Placeable, Int, Int>>(measurables.size)
        measurables.forEachIndexed { index, measurable ->
            val child = node.children.getOrNull(index)
            val b = parseAbsoluteLayoutBounds(child)
            val wPx = if (b.w >= 0.0) {
                if (b.wProp) (b.w * hostW).roundToInt().coerceIn(0, hostW.coerceAtLeast(0))
                else b.w.dp.roundToPx().coerceIn(0, hostW.coerceAtLeast(0))
            } else -1
            val hPx = if (b.h >= 0.0) {
                if (b.hProp) (b.h * hostH).roundToInt().coerceIn(0, hostH.coerceAtLeast(0))
                else b.h.dp.roundToPx().coerceIn(0, hostH.coerceAtLeast(0))
            } else -1
            val childConstraints = Constraints(
                minWidth = if (wPx >= 0) wPx else 0,
                maxWidth = if (wPx >= 0) wPx else hostW.coerceAtLeast(0),
                minHeight = if (hPx >= 0) hPx else 0,
                maxHeight = if (hPx >= 0) hPx else hostH.coerceAtLeast(0)
            )
            val p = measurable.measure(childConstraints)
            val xPx = if (b.xProp) {
                (b.x * (hostW - p.width).coerceAtLeast(0)).roundToInt()
            } else {
                b.x.dp.roundToPx()
            }
            val yPx = if (b.yProp) {
                (b.y * (hostH - p.height).coerceAtLeast(0)).roundToInt()
            } else {
                b.y.dp.roundToPx()
            }
            placed.add(Triple(p, xPx, yPx))
        }
        layout(hostW.coerceAtLeast(0), hostH.coerceAtLeast(0)) {
            placed.forEach { (p, x, y) -> p.placeRelative(x, y) }
        }
    }
}

private fun Any?.dpSizePx(scope: androidx.compose.ui.layout.MeasureScope): Int {
    val dp = ssDouble(this).dp
    return with(scope) { dp.roundToPx() }
}

@Composable
private fun TalkDSLDatePicker(node: TalkDSLWidget, onChanged: () -> Unit) {
    // HOST_PARITY: DatePickerNativeDialog — MAUI DatePicker backed by native android.app.DatePickerDialog.
    val ctx = LocalContext.current
    val rawProp = node.stringProp(""value"", """").ifBlank { node.stringProp(""date"", """") }.trim()
    val fmtProp = node.stringProp(""format"", """").trim()
    val onChange = node.prop(""onChange"")
    val fg = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
        ?: Color(0xFF17151F)
    val bgProp = parseComposeColor(node.colorProp(""backgroundColor""))
    val surfaceBg = if (bgProp != null && bgProp != Color.Transparent) bgProp else Color(0xFFF6F5FA)

    fun parseToIso(raw: String): Triple<Int, Int, Int> {
        val cal = java.util.Calendar.getInstance()
        val isoRegex = Regex(""^(\\d{4})-(\\d{1,2})-(\\d{1,2})$"")
        val usRegex = Regex(""^(\\d{1,2})/(\\d{1,2})/(\\d{4})$"")
        isoRegex.matchEntire(raw)?.let { m ->
            val y = m.groupValues[1].toIntOrNull()
            val mo = m.groupValues[2].toIntOrNull()
            val d = m.groupValues[3].toIntOrNull()
            if (y != null && mo != null && d != null && mo in 1..12 && d in 1..31) {
                return Triple(y, mo - 1, d)
            }
        }
        usRegex.matchEntire(raw)?.let { m ->
            val mo = m.groupValues[1].toIntOrNull()
            val d = m.groupValues[2].toIntOrNull()
            val y = m.groupValues[3].toIntOrNull()
            if (y != null && mo != null && d != null && mo in 1..12 && d in 1..31) {
                return Triple(y, mo - 1, d)
            }
        }
        return Triple(
            cal.get(java.util.Calendar.YEAR),
            cal.get(java.util.Calendar.MONTH),
            cal.get(java.util.Calendar.DAY_OF_MONTH)
        )
    }

    fun formatIso(y: Int, monthZeroBased: Int, day: Int): String =
        ""%04d-%02d-%02d"".format(java.util.Locale.US, y, monthZeroBased + 1, day)

    fun formatDisplay(y: Int, monthZeroBased: Int, day: Int, fmt: String): String {
        val cal = java.util.Calendar.getInstance().apply { set(y, monthZeroBased, day, 0, 0, 0) }
        val pattern = when (fmt) {
            ""D"" -> ""EEEE, MMMM d, yyyy""
            ""d"", """" -> ""M/d/yyyy""
            else -> fmt
        }
        return try {
            java.text.SimpleDateFormat(pattern, java.util.Locale.US).format(cal.time)
        } catch (_: Throwable) {
            java.text.SimpleDateFormat(""M/d/yyyy"", java.util.Locale.US).format(cal.time)
        }
    }

    val initialTriple = parseToIso(rawProp)
    val initialIso = formatIso(initialTriple.first, initialTriple.second, initialTriple.third)
    var localIso by remember(rawProp) { mutableStateOf(initialIso) }
    val activeIso = if (onChange != null && rawProp.isNotBlank()) initialIso else localIso
    val (year, month, day) = parseToIso(activeIso)
    val displayText = formatDisplay(year, month, day, fmtProp)

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
        modifier = Modifier
            .fillMaxWidth()
            .then(node.marginMod())
            .then(node.boxSize())
            .defaultMinSize(minHeight = 46.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(surfaceBg, RoundedCornerShape(12.dp))
            .border(1.dp, Color(0xFFD9D5E6), RoundedCornerShape(12.dp))
            .clickable {
                android.app.DatePickerDialog(
                    ctx,
                    { _, pickedY, pickedM, pickedD ->
                        val nextIso = formatIso(pickedY, pickedM, pickedD)
                        localIso = nextIso
                        if (onChange != null) {
                            ssCallBlock(onChange, nextIso)
                            onChanged()
                        }
                    },
                    year,
                    month,
                    day
                ).show()
            }
            .padding(horizontal = 14.dp, vertical = 12.dp)
    ) {
        Text(
            text = displayText,
            color = fg,
            fontSize = 16.sp,
            fontWeight = FontWeight.Medium
        )
        Text(
            text = ""▾"",
            color = Color(0xFF5B5670),
            fontSize = 14.sp
        )
    }
}

@Composable
private fun TalkDSLTimePicker(node: TalkDSLWidget, onChanged: () -> Unit) {
    // HOST_PARITY: TimePickerNativeDialog — MAUI TimePicker backed by native android.app.TimePickerDialog.
    val ctx = LocalContext.current
    val rawProp = node.stringProp(""value"", """").ifBlank { node.stringProp(""time"", """") }.trim()
    val fmtProp = node.stringProp(""format"", """").trim()
    val onChange = node.prop(""onChange"")
    val fg = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
        ?: Color(0xFF17151F)
    val bgProp = parseComposeColor(node.colorProp(""backgroundColor""))
    val surfaceBg = if (bgProp != null && bgProp != Color.Transparent) bgProp else Color(0xFFF6F5FA)

    fun parseTime(raw: String): Pair<Int, Int> {
        val m12 = Regex(""^(\\d{1,2}):(\\d{2})(?::(\\d{2}))?\\s*([AaPp][Mm])$"").matchEntire(raw)
        if (m12 != null) {
            var h = m12.groupValues[1].toIntOrNull() ?: 9
            val min = (m12.groupValues[2].toIntOrNull() ?: 0).coerceIn(0, 59)
            val ampm = m12.groupValues[4].uppercase(java.util.Locale.US)
            if (ampm == ""PM"" && h < 12) h += 12
            if (ampm == ""AM"" && h == 12) h = 0
            return Pair(h.coerceIn(0, 23), min)
        }
        val m24 = Regex(""^(\\d{1,2}):(\\d{2})(?::(\\d{2}))?$"").matchEntire(raw)
        if (m24 != null) {
            val h = (m24.groupValues[1].toIntOrNull() ?: 9).coerceIn(0, 23)
            val min = (m24.groupValues[2].toIntOrNull() ?: 0).coerceIn(0, 59)
            return Pair(h, min)
        }
        return Pair(9, 0)
    }

    fun formatTime(hour24: Int, minute: Int, fmt: String): String {
        val cal = java.util.Calendar.getInstance().apply {
            set(java.util.Calendar.HOUR_OF_DAY, hour24)
            set(java.util.Calendar.MINUTE, minute)
            set(java.util.Calendar.SECOND, 0)
        }
        val pattern = when (fmt) {
            ""T"" -> ""h:mm:ss a""
            ""t"", """" -> ""h:mm a""
            else -> fmt
        }
        return try {
            java.text.SimpleDateFormat(pattern, java.util.Locale.US).format(cal.time)
        } catch (_: Throwable) {
            java.text.SimpleDateFormat(""h:mm a"", java.util.Locale.US).format(cal.time)
        }
    }

    val initialPair = parseTime(rawProp)
    val initialStr = formatTime(initialPair.first, initialPair.second, fmtProp)
    var localTime by remember(rawProp) { mutableStateOf(initialStr) }
    val activeStr = if (onChange != null && rawProp.isNotBlank()) initialStr else localTime
    val (hour, minute) = parseTime(activeStr)
    val displayText = formatTime(hour, minute, fmtProp)

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
        modifier = Modifier
            .fillMaxWidth()
            .then(node.marginMod())
            .then(node.boxSize())
            .defaultMinSize(minHeight = 46.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(surfaceBg, RoundedCornerShape(12.dp))
            .border(1.dp, Color(0xFFD9D5E6), RoundedCornerShape(12.dp))
            .clickable {
                android.app.TimePickerDialog(
                    ctx,
                    { _, pickedH, pickedM ->
                        val nextStr = formatTime(pickedH, pickedM, fmtProp)
                        localTime = nextStr
                        if (onChange != null) {
                            ssCallBlock(onChange, nextStr)
                            onChanged()
                        }
                    },
                    hour,
                    minute,
                    false
                ).show()
            }
            .padding(horizontal = 14.dp, vertical = 12.dp)
    ) {
        Text(
            text = displayText,
            color = fg,
            fontSize = 16.sp,
            fontWeight = FontWeight.Medium
        )
        Text(
            text = ""▾"",
            color = Color(0xFF5B5670),
            fontSize = 14.sp
        )
    }
}

@Composable
private fun TalkDSLPicker(node: TalkDSLWidget, onChanged: () -> Unit) {
    // HOST_PARITY: PickerControl — MAUI Picker backed by native Android single-choice AlertDialog.
    val ctx = LocalContext.current
    val items = ((node.prop(""items"") as? List<*>) ?: emptyList<Any?>())
        .map { ssAsString(it) }
        .filter { it.isNotEmpty() }
    val selectedProp = node.stringProp(""selectedItem"", """")
    val title = node.stringProp(""title"", """").ifBlank { node.stringProp(""placeholder"", """") }
    val onSelect = node.prop(""onSelect"") ?: node.prop(""onChange"")
    var localSelected by remember(selectedProp) { mutableStateOf(selectedProp) }
    val current = if (onSelect != null && selectedProp.isNotEmpty()) selectedProp else localSelected
    val fg = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
        ?: Color(0xFF17151F)
    val displayText = if (current.isNotEmpty()) current else if (title.isNotEmpty()) title else ""Select…""
    val isPlaceholder = current.isEmpty()

    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.SpaceBetween,
        modifier = Modifier
            .fillMaxWidth()
            .then(node.marginMod())
            .then(node.boxSize())
            .defaultMinSize(minHeight = 46.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(Color(0xFFF6F5FA), RoundedCornerShape(12.dp))
            .border(1.dp, Color(0xFFD9D5E6), RoundedCornerShape(12.dp))
            .clickable(enabled = items.isNotEmpty()) {
                val arr = items.toTypedArray()
                val checkedIdx = items.indexOf(current)
                val builder = android.app.AlertDialog.Builder(ctx)
                if (title.isNotEmpty()) builder.setTitle(title)
                builder.setSingleChoiceItems(arr, checkedIdx) { dialog, which ->
                    val picked = items[which]
                    localSelected = picked
                    dialog.dismiss()
                    if (onSelect != null) {
                        ssCallBlock(onSelect, picked)
                        onChanged()
                    }
                }
                builder.setNegativeButton(""Cancel"", null)
                builder.show()
            }
            .padding(horizontal = 14.dp, vertical = 12.dp)
    ) {
        Text(
            text = displayText,
            color = if (isPlaceholder) Color(0xFF7B7490) else fg,
            fontSize = 16.sp,
            fontWeight = if (isPlaceholder) FontWeight.Normal else FontWeight.Medium
        )
        Text(
            text = ""▾"",
            color = Color(0xFF5B5670),
            fontSize = 14.sp
        )
    }
}

@Composable
private fun TalkDSLStepper(node: TalkDSLWidget, onChanged: () -> Unit) {
    // HOST_PARITY: StepperControl — MAUI Stepper (− / + segmented control with min/max/increment/onChange).
    val rawMin = node.doubleProp(""min"", 0.0)
    val rawMax = node.doubleProp(""max"", 100.0)
    val min = minOf(rawMin, rawMax)
    val max = maxOf(rawMin, rawMax)
    val rawStep = node.doubleProp(""increment"", 1.0)
    val step = if (rawStep > 0.0) rawStep else 1.0
    val propVal = node.doubleProp(""value"", min).coerceIn(min, max)
    val onChange = node.prop(""onChange"")
    var localVal by remember(propVal) { mutableStateOf(propVal) }
    val current = if (onChange != null) propVal else localVal
    val canDec = current > min + step * 0.001
    val canInc = current < max - step * 0.001
    val accent = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
        ?: Color(0xFF512BD4)

    fun applyStep(delta: Double) {
        var next = (current + delta).coerceIn(min, max)
        next = kotlin.math.round(next * 10000.0) / 10000.0
        if (kotlin.math.abs(next - max) < step * 0.01) next = max
        if (kotlin.math.abs(next - min) < step * 0.01) next = min
        localVal = next
        if (onChange != null) {
            ssCallBlock(onChange, next)
            onChanged()
        }
    }

    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier
            .then(node.marginMod())
            .then(node.boxSize())
            .clip(RoundedCornerShape(12.dp))
            .background(Color(0xFFF3F1FA), RoundedCornerShape(12.dp))
            .border(1.dp, Color(0xFFD9D5E6), RoundedCornerShape(12.dp))
    ) {
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .width(56.dp)
                .height(42.dp)
                .clickable(enabled = canDec) { applyStep(-step) }
        ) {
            Text(
                text = ""−"",
                fontSize = 22.sp,
                fontWeight = FontWeight.Medium,
                color = if (canDec) accent else Color(0xFFB5B0C4)
            )
        }
        Box(
            modifier = Modifier
                .width(1.dp)
                .height(24.dp)
                .background(Color(0xFFD9D5E6))
        )
        Box(
            contentAlignment = Alignment.Center,
            modifier = Modifier
                .width(56.dp)
                .height(42.dp)
                .clickable(enabled = canInc) { applyStep(step) }
        ) {
            Text(
                text = ""+"",
                fontSize = 22.sp,
                fontWeight = FontWeight.Medium,
                color = if (canInc) accent else Color(0xFFB5B0C4)
            )
        }
    }
}

@Composable
private fun talkdslFontFamily(name: String): FontFamily {
    if (name.isBlank()) return FontFamily.Default
    val key = name.lowercase().filter { it.isLetterOrDigit() }
    val ctx = LocalContext.current
    val id = ctx.resources.getIdentifier(key, ""font"", ctx.packageName)
    if (id == 0) return FontFamily.Default
    return FontFamily(Font(id))
}

private fun parseComposeColor(color: TalkDSLColor?): Color? {
    if (color == null) return null
    val a = ((color.argb ushr 24) and 0xFF).toInt()
    val r = ((color.argb ushr 16) and 0xFF).toInt()
    val g = ((color.argb ushr 8) and 0xFF).toInt()
    val b = (color.argb and 0xFF).toInt()
    return Color(red = r / 255f, green = g / 255f, blue = b / 255f, alpha = a / 255f)
}

private enum class TalkDSLGridTrackKind { AUTO, FIXED, STAR }
private data class TalkDSLGridTrack(val kind: TalkDSLGridTrackKind, val value: Float)

private fun TalkDSLWidget.hasStarRow(): Boolean {
    val rowSpec = stringProp(""rowHeights"", """")
    if (rowSpec.contains(""*"")) return true
    return rowSpec.isBlank() && doubleProp(""rows"", 1.0) > 1.0
}

private fun parseTalkDSLGridTracks(spec: String, count: Int): List<TalkDSLGridTrack> {
    val parts = spec.split(',').map { it.trim() }.filter { it.isNotEmpty() }
    return List(count.coerceAtLeast(1)) { i ->
        val token = parts.getOrElse(i) { ""*"" }
        when {
            token.equals(""auto"", ignoreCase = true) -> TalkDSLGridTrack(TalkDSLGridTrackKind.AUTO, 0f)
            token == ""*"" -> TalkDSLGridTrack(TalkDSLGridTrackKind.STAR, 1f)
            token.endsWith(""*"") -> {
                val w = token.dropLast(1).toFloatOrNull()?.takeIf { it > 0f } ?: 1f
                TalkDSLGridTrack(TalkDSLGridTrackKind.STAR, w)
            }
            token.toFloatOrNull() != null -> TalkDSLGridTrack(TalkDSLGridTrackKind.FIXED, token.toFloat().coerceAtLeast(0f))
            else -> TalkDSLGridTrack(TalkDSLGridTrackKind.STAR, 1f)
        }
    }
}

@Composable
private fun TalkDSLGrid(node: TalkDSLWidget, onChanged: () -> Unit) {
    val spacing = node.doubleProp(""spacing"", 0.0).dp
    val colSpec = node.stringProp(""columnWidths"", """")
    val rowSpec = node.stringProp(""rowHeights"", """")
    val visible = node.children.filter { child ->
        val vis = child.prop(""visible"")
        vis == null || ssBool(vis)
    }
    val declaredCols = colSpec.split(',').map { it.trim() }.count { it.isNotEmpty() }
    val declaredRows = rowSpec.split(',').map { it.trim() }.count { it.isNotEmpty() }
    var colCount = maxOf(1, node.doubleProp(""columns"", 1.0).toInt(), declaredCols)
    var rowCount = maxOf(1, node.doubleProp(""rows"", 1.0).toInt(), declaredRows)
    visible.forEach { child ->
        val r = child.doubleProp(""row"", 0.0).toInt().coerceAtLeast(0)
        val c = child.doubleProp(""column"", 0.0).toInt().coerceAtLeast(0)
        val rs = child.doubleProp(""rowSpan"", 1.0).toInt().coerceAtLeast(1)
        val cs = child.doubleProp(""columnSpan"", 1.0).toInt().coerceAtLeast(1)
        if (r + rs > rowCount) rowCount = r + rs
        if (c + cs > colCount) colCount = c + cs
    }
    val colTracks = parseTalkDSLGridTracks(colSpec, colCount)
    val rowTracks = parseTalkDSLGridTracks(rowSpec, rowCount)
    val gridBg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
    val brushStart = parseComposeColor(node.colorProp(""backgroundBrushStart"") ?: node.colorProp(""fillStart""))
    val brushEnd = parseComposeColor(node.colorProp(""backgroundBrushEnd"") ?: node.colorProp(""fillEnd""))
    val fillHeight = node.hasStarRow() && node.prop(""height"") == null && !LocalTalkDSLUnboundedHeight.current
    val bgMod = if (brushStart != null && brushEnd != null) {
        Modifier.background(Brush.linearGradient(listOf(brushStart, brushEnd), start = Offset.Zero, end = Offset.Infinite))
    } else {
        Modifier.background(gridBg)
    }
    val onTap = node.prop(""onTap"")
    // HOST_PARITY: GridStarRowInScroll — a star-row Grid inside ScrollView must wrap.
    // fillMaxHeight() under an unbounded scroll collapses the rows to 0 and the list vanishes.
    // Parent VerticalStack must also skip weight/fillMaxSize for those Grids (LocalTalkDSLUnboundedHeight).
    BoxWithConstraints(
        modifier = Modifier
            .then(node.marginMod())
            .fillMaxWidth()
            .then(node.boxSize())
    ) {
    val fillBounded = fillHeight && constraints.hasBoundedHeight
    SubcomposeLayout(
        modifier = Modifier
            .fillMaxWidth()
            .then(if (fillBounded) Modifier.fillMaxHeight() else Modifier)
            .then(bgMod)
            .then(if (onTap != null) Modifier.clickable { ssCallBlock(onTap); onChanged() } else Modifier)
            .then(node.paddingMod())
    ) { constraints ->
        val spacingPx = spacing.roundToPx().coerceAtLeast(0)
        val colGaps = spacingPx * (colCount - 1).coerceAtLeast(0)
        val rowGaps = spacingPx * (rowCount - 1).coerceAtLeast(0)
        val maxW = if (constraints.hasBoundedWidth) constraints.maxWidth else 100000
        val maxH = if (constraints.hasBoundedHeight) constraints.maxHeight else 100000

        data class CellSpec(
            val idx: Int,
            val child: TalkDSLWidget,
            val row: Int,
            val col: Int,
            val rowSpan: Int,
            val colSpan: Int
        )
        val cells = visible.mapIndexed { idx, child ->
            val r = child.doubleProp(""row"", 0.0).toInt().coerceIn(0, rowCount - 1)
            val c = (if (child.prop(""column"") != null) child.doubleProp(""column"", 0.0).toInt() else if (rowCount == 1) idx else 0).coerceIn(0, colCount - 1)
            val rs = child.doubleProp(""rowSpan"", 1.0).toInt().coerceAtLeast(1).coerceAtMost(rowCount - r)
            val cs = child.doubleProp(""columnSpan"", 1.0).toInt().coerceAtLeast(1).coerceAtMost(colCount - c)
            CellSpec(idx, child, r, c, rs, cs)
        }

        // HOST_PARITY: GridSpanAutoColumn — Auto columns include row-spanning children (colSpan==1).
        // Pass 1: Column widths (FIXED, AUTO from colSpan==1 children, STAR from remaining width).
        val colWidths = IntArray(colCount)
        var fixedAutoW = 0
        var starSumW = 0f
        var lastStarCol = -1
        for (c in 0 until colCount) {
            val t = colTracks[c]
            when (t.kind) {
                TalkDSLGridTrackKind.FIXED -> {
                    colWidths[c] = t.value.dp.roundToPx().coerceAtLeast(0)
                    fixedAutoW += colWidths[c]
                }
                TalkDSLGridTrackKind.AUTO -> {
                    var best = 0
                    cells.filter { it.col == c && it.colSpan == 1 }.forEach { cell ->
                        val measurables = subcompose(""col_auto_${c}_${cell.idx}"") {
                            CompositionLocalProvider(LocalTalkDSLMeasureWrap provides true) {
                                RenderWidget(cell.child, onChanged)
                            }
                        }
                        val loose = Constraints(0, maxW.coerceAtLeast(0), 0, maxH.coerceAtLeast(0))
                        measurables.forEach { m ->
                            val w = m.measure(loose).width
                            if (w > best) best = w
                        }
                    }
                    colWidths[c] = best
                    fixedAutoW += best
                }
                TalkDSLGridTrackKind.STAR -> {
                    starSumW += t.value
                    lastStarCol = c
                }
            }
        }
        if (starSumW > 0f) {
            val availStarW = (maxW - colGaps - fixedAutoW).coerceAtLeast(0)
            var allocated = 0
            for (c in 0 until colCount) {
                if (colTracks[c].kind == TalkDSLGridTrackKind.STAR) {
                    val w = if (c == lastStarCol) (availStarW - allocated).coerceAtLeast(0)
                        else (availStarW * (colTracks[c].value / starSumW)).roundToInt().coerceAtLeast(0)
                    colWidths[c] = w
                    allocated += w
                }
            }
        }

        fun spanWidth(col: Int, colSpan: Int): Int {
            var sum = spacingPx * (colSpan - 1).coerceAtLeast(0)
            for (c in col until (col + colSpan).coerceAtMost(colCount)) sum += colWidths[c]
            return sum.coerceAtLeast(0)
        }

        // Pass 2: Row heights (FIXED, AUTO from rowSpan==1 children at resolved cellW, STAR from remaining height).
        val rowHeights = IntArray(rowCount)
        var fixedAutoH = 0
        var starSumH = 0f
        var lastStarRow = -1
        for (r in 0 until rowCount) {
            val t = rowTracks[r]
            when (t.kind) {
                TalkDSLGridTrackKind.FIXED -> {
                    rowHeights[r] = t.value.dp.roundToPx().coerceAtLeast(0)
                    fixedAutoH += rowHeights[r]
                }
                TalkDSLGridTrackKind.AUTO -> {
                    var best = 0
                    cells.filter { it.row == r && it.rowSpan == 1 }.forEach { cell ->
                        val cw = spanWidth(cell.col, cell.colSpan)
                        val measurables = subcompose(""row_auto_${r}_${cell.idx}"") {
                            CompositionLocalProvider(LocalTalkDSLMeasureWrap provides true) {
                                RenderWidget(cell.child, onChanged)
                            }
                        }
                        val loose = Constraints(0, cw.coerceAtLeast(0), 0, maxH.coerceAtLeast(0))
                        measurables.forEach { m ->
                            val h = m.measure(loose).height
                            if (h > best) best = h
                        }
                    }
                    rowHeights[r] = best
                    fixedAutoH += best
                }
                TalkDSLGridTrackKind.STAR -> {
                    starSumH += t.value
                    lastStarRow = r
                }
            }
        }
        if (starSumH > 0f) {
            if (constraints.hasBoundedHeight) {
                val availStarH = (maxH - rowGaps - fixedAutoH).coerceAtLeast(0)
                var allocated = 0
                for (r in 0 until rowCount) {
                    if (rowTracks[r].kind == TalkDSLGridTrackKind.STAR) {
                        val h = if (r == lastStarRow) (availStarH - allocated).coerceAtLeast(0)
                            else (availStarH * (rowTracks[r].value / starSumH)).roundToInt().coerceAtLeast(0)
                        rowHeights[r] = h
                        allocated += h
                    }
                }
            } else {
                for (r in 0 until rowCount) {
                    if (rowTracks[r].kind == TalkDSLGridTrackKind.STAR) {
                        var best = 0
                        cells.filter { it.row == r && it.rowSpan == 1 }.forEach { cell ->
                            val cw = spanWidth(cell.col, cell.colSpan)
                            val measurables = subcompose(""row_star_${r}_${cell.idx}"") {
                                CompositionLocalProvider(LocalTalkDSLMeasureWrap provides true) {
                                    RenderWidget(cell.child, onChanged)
                                }
                            }
                            val loose = Constraints(0, cw.coerceAtLeast(0), 0, maxH.coerceAtLeast(0))
                            measurables.forEach { m ->
                                val h = m.measure(loose).height
                                if (h > best) best = h
                            }
                        }
                        rowHeights[r] = best.coerceAtLeast(44.dp.roundToPx())
                    }
                }
            }
        }

        val colOffsets = IntArray(colCount)
        for (c in 1 until colCount) colOffsets[c] = colOffsets[c - 1] + colWidths[c - 1] + spacingPx
        val rowOffsets = IntArray(rowCount)
        for (r in 1 until rowCount) rowOffsets[r] = rowOffsets[r - 1] + rowHeights[r - 1] + spacingPx

        fun spanHeight(row: Int, rowSpan: Int): Int {
            var sum = spacingPx * (rowSpan - 1).coerceAtLeast(0)
            for (r in row until (row + rowSpan).coerceAtMost(rowCount)) sum += rowHeights[r]
            return sum.coerceAtLeast(0)
        }

        // Pass 3: Measure & place every child in its spanned rectangle.
        val placed = cells.map { cell ->
            val cw = spanWidth(cell.col, cell.colSpan)
            val ch = spanHeight(cell.row, cell.rowSpan)
            val hasExplicitW = cell.child.prop(""width"") != null
            val hasExplicitH = cell.child.prop(""height"") != null
            val align = cell.child.stringProp(""alignment"").trimStart('#').lowercase()
            val valign = cell.child.stringProp(""verticalAlignment"").trimStart('#').lowercase()
            val hugW = align.contains(""start"") || align.contains(""end"") || align.contains(""center"") ||
                align.contains(""left"") || align.contains(""right"") || align.contains(""lead"") || align.contains(""trail"")
            val hugH = valign.contains(""top"") || valign.contains(""bottom"") || valign.contains(""center"") ||
                valign.contains(""start"") || valign.contains(""end"") || valign.contains(""middle"")
            val childConstraints = Constraints(
                minWidth = if (hasExplicitW || hugW) 0 else cw,
                maxWidth = cw,
                minHeight = if (hasExplicitH || hugH) 0 else ch,
                maxHeight = ch
            )
            val placeables = subcompose(""cell_${cell.idx}"") {
                CompositionLocalProvider(
                    LocalTalkDSLGridCell provides true,
                    LocalTalkDSLMeasureWrap provides false
                ) {
                    RenderWidget(cell.child, onChanged)
                }
            }.map { it.measure(childConstraints) }
            Triple(cell, Pair(cw, ch), placeables)
        }

        val totalW = (colWidths.sum() + colGaps).coerceIn(constraints.minWidth, constraints.maxWidth)
        val totalH = (rowHeights.sum() + rowGaps).coerceIn(
            constraints.minHeight,
            if (constraints.hasBoundedHeight) constraints.maxHeight else Int.MAX_VALUE
        )
        layout(totalW, totalH) {
            placed.forEach { (cell, dims, placeables) ->
                val (cw, ch) = dims
                val x0 = colOffsets[cell.col]
                val y0 = rowOffsets[cell.row]
                val hasExplicitW = cell.child.prop(""width"") != null
                val hasExplicitH = cell.child.prop(""height"") != null
                val align = cell.child.stringProp(""alignment"").trimStart('#').lowercase()
                val valign = cell.child.stringProp(""verticalAlignment"").trimStart('#').lowercase()
                placeables.forEach { p ->
                    val dx = when {
                        align.contains(""end"") || align.contains(""right"") || align.contains(""trail"") ->
                            (cw - p.width).coerceAtLeast(0)
                        align.contains(""center"") || align.contains(""middle"") || (hasExplicitW && align.isBlank()) ->
                            ((cw - p.width) / 2).coerceAtLeast(0)
                        else -> 0
                    }
                    val dy = when {
                        valign.contains(""bottom"") || valign.contains(""end"") ->
                            (ch - p.height).coerceAtLeast(0)
                        valign.contains(""center"") || valign.contains(""middle"") || (hasExplicitH && valign.isBlank()) ->
                            ((ch - p.height) / 2).coerceAtLeast(0)
                        else -> 0
                    }
                    p.placeRelative(x0 + dx, y0 + dy)
                }
            }
        }
    }
    }
}

private fun talkdslFetchImageBitmap(startUrl: String): androidx.compose.ui.graphics.ImageBitmap? {
    return runCatching {
        var current = startUrl
        var redirects = 0
        while (redirects < 6) {
            val conn = (java.net.URL(current).openConnection() as java.net.HttpURLConnection).apply {
                instanceFollowRedirects = true
                connectTimeout = 10_000
                readTimeout = 15_000
                setRequestProperty(""User-Agent"", ""TalkDSL/1.0 (Android)"")
            }
            val code = conn.responseCode
            if (code in listOf(301, 302, 303, 307, 308)) {
                val loc = conn.getHeaderField(""Location"") ?: return null
                conn.disconnect()
                current = java.net.URL(java.net.URL(current), loc).toString()
                redirects++
                continue
            }
            if (code !in 200..299) {
                conn.disconnect()
                return null
            }
            return conn.inputStream.use { stream ->
                android.graphics.BitmapFactory.decodeStream(stream)?.asImageBitmap()
            }.also { conn.disconnect() }
        }
        null
    }.getOrNull()
}

private fun talkdslWebMimeType(path: String): Pair<String, String?> {
    val clean = path.substringBefore('?').substringBefore('#').lowercase()
    return when {
        clean.endsWith("".wasm"") -> ""application/wasm"" to null
        clean.endsWith("".js"") || clean.endsWith("".mjs"") -> ""application/javascript"" to ""UTF-8""
        clean.endsWith("".css"") -> ""text/css"" to ""UTF-8""
        clean.endsWith("".html"") || clean.endsWith("".htm"") -> ""text/html"" to ""UTF-8""
        clean.endsWith("".json"") -> ""application/json"" to ""UTF-8""
        clean.endsWith("".svg"") -> ""image/svg+xml"" to ""UTF-8""
        clean.endsWith("".png"") -> ""image/png"" to null
        clean.endsWith("".jpg"") || clean.endsWith("".jpeg"") -> ""image/jpeg"" to null
        clean.endsWith("".gif"") -> ""image/gif"" to null
        clean.endsWith("".webp"") -> ""image/webp"" to null
        clean.endsWith("".ico"") -> ""image/x-icon"" to null
        clean.endsWith("".woff"") -> ""font/woff"" to null
        clean.endsWith("".woff2"") -> ""font/woff2"" to null
        clean.endsWith("".ttf"") -> ""font/ttf"" to null
        clean.endsWith("".otf"") -> ""font/otf"" to null
        clean.endsWith("".eot"") -> ""application/vnd.ms-fontobject"" to null
        else -> ""application/octet-stream"" to null
    }
}

private fun talkdslOpenLocalWebAsset(
    context: android.content.Context,
    bucket: String,
    relPath: String
): android.webkit.WebResourceResponse {
    val safeBucket = bucket.trim().trim('/')
    val safePath = relPath.trimStart('/').substringBefore('?').substringBefore('#')
    val headers = mapOf(
        ""Access-Control-Allow-Origin"" to ""*"",
        ""Cache-Control"" to ""no-cache""
    )
    if (safeBucket.isEmpty() || safeBucket.contains("".."") || safePath.contains("".."")) {
        return android.webkit.WebResourceResponse(
            ""text/plain"", ""UTF-8"", 400, ""Bad Request"", headers,
            java.io.ByteArrayInputStream(""Invalid asset path"".toByteArray())
        )
    }
    val assetPath = ""$safeBucket/$safePath""
    val stream = try {
        context.assets.open(assetPath)
    } catch (_: Throwable) {
        val leaf = safePath.substringAfterLast('/')
        if (!leaf.contains('.')) {
            try {
                val fallback = context.assets.open(""$safeBucket/index.html"")
                return android.webkit.WebResourceResponse(""text/html"", ""UTF-8"", 200, ""OK"", headers, fallback)
            } catch (_: Throwable) {
                null
            }
        } else {
            null
        }
    }
    if (stream == null) {
        return android.webkit.WebResourceResponse(
            ""text/plain"", ""UTF-8"", 404, ""Not Found"", headers,
            java.io.ByteArrayInputStream(""Not Found: $assetPath"".toByteArray())
        )
    }
    val (mime, encoding) = talkdslWebMimeType(safePath)
    return android.webkit.WebResourceResponse(mime, encoding, 200, ""OK"", headers, stream)
}
";

    private static void WriteGradleWrapper(string androidDir)
    {
        // Thin launcher: GUI apps (TalkDSL Studio) often lack Homebrew on PATH.
        var gradlew = Path.Combine(androidDir, "gradlew");
        var script = @"#!/bin/sh
DIR=""$(cd ""$(dirname ""$0"")"" && pwd)""
resolve_gradle() {
  if command -v gradle >/dev/null 2>&1; then
    command -v gradle
    return
  fi
  for c in \
    ""/opt/homebrew/bin/gradle"" \
    ""/usr/local/bin/gradle"" \
    ""$HOME/.sdkman/candidates/gradle/current/bin/gradle"" \
    ""$HOME/gradle/bin/gradle""
  do
    if [ -x ""$c"" ]; then
      echo ""$c""
      return
    fi
  done
  return 1
}
GRADLE_BIN=""$(resolve_gradle)"" || {
  echo ""gradle not found (PATH + Homebrew/sdkman candidates). Install Gradle or add it to PATH."" >&2
  exit 1
}
exec ""$GRADLE_BIN"" -p ""$DIR"" ""$@""
";
        File.WriteAllText(gradlew, script);
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                var chmod = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "chmod",
                    Arguments = $"+x \"{gradlew}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                });
                chmod?.WaitForExit(5000);
            }
        }
        catch
        {
            // best-effort
        }
    }
}
