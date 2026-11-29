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
        ResolvedProjectSpec? spec)
    {
        var projectName = spec?.Definition.Name ?? "SmallSharpApp";
        var entryClass = spec?.Definition.EntryClass
            ?? classes.FirstOrDefault(c => IsMvu(classes, c))?.Name
            ?? "CounterApp";
        var appId = "com.smallsharp." + Sanitize(projectName);

        var srcDir = Path.Combine(androidDir, "app", "src", "main", "java", "com", "smallsharp", "generated");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(Path.Combine(androidDir, "app", "src", "main", "res", "values"));
        Directory.CreateDirectory(Path.Combine(androidDir, "gradle", "wrapper"));

        File.WriteAllText(Path.Combine(srcDir, $"{projectName}.kt"), AdaptKotlinSourceForAndroid(projectKtSource));
        File.WriteAllText(Path.Combine(srcDir, "AppFactory.kt"), EmitAppFactory(classes));
        File.WriteAllText(Path.Combine(srcDir, "MainActivity.kt"), EmitMainActivity(entryClass, projectName));
        File.WriteAllText(Path.Combine(srcDir, "ComposeWidgets.kt"), EmitComposeWidgets());
        File.WriteAllText(Path.Combine(androidDir, "app", "src", "main", "AndroidManifest.xml"), EmitManifest(appId));
        File.WriteAllText(Path.Combine(androidDir, "app", "src", "main", "res", "values", "strings.xml"),
            $"<resources><string name=\"app_name\">{EscapeXml(projectName)}</string></resources>\n");
        File.WriteAllText(Path.Combine(androidDir, "settings.gradle.kts"), EmitSettings(projectName));
        File.WriteAllText(Path.Combine(androidDir, "build.gradle.kts"), EmitRootBuild());
        File.WriteAllText(Path.Combine(androidDir, "app", "build.gradle.kts"), EmitAppBuild(appId));
        File.WriteAllText(Path.Combine(androidDir, "gradle.properties"),
            "org.gradle.jvmargs=-Xmx2048m -Dfile.encoding=UTF-8\nandroid.useAndroidX=true\nkotlin.code.style=official\n");
        WriteGradleWrapper(androidDir);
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
    private static string AdaptKotlinSourceForAndroid(string source)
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

        // Replace SmallSharpHttp.get body.
        s = RegexReplace(s,
            @"object SmallSharpHttp \{[\s\S]*?\n\}\n\nsealed class SmallSharpCmd",
            AndroidHttpObject + "\n\nsealed class SmallSharpCmd");

        // Replace DevInspector with Android-safe stub (OkHttp-free; browser resume via LAN can come later).
        s = RegexReplace(s,
            @"object SmallSharpDevInspector \{[\s\S]*\}\s*\z",
            AndroidDevInspectorStub);

        return s;
    }

    private static string RegexReplace(string input, string pattern, string replacement)
        => System.Text.RegularExpressions.Regex.Replace(input, pattern, replacement,
            System.Text.RegularExpressions.RegexOptions.Multiline);

    private const string AndroidHttpObject =
@"object SmallSharpHttp {
    fun get(urlObj: Any?): SmallSharpTask {
        val url = ssAsString(urlObj)
        return try {
            val fut = CompletableFuture.supplyAsync({
                val conn = (URL(url).openConnection() as HttpURLConnection).apply {
                    connectTimeout = 15_000
                    readTimeout = 15_000
                    requestMethod = ""GET""
                }
                val code = conn.responseCode
                if (code >= 400) throw SmallSharpTaskException(""HTTP $code ($url)"")
                conn.inputStream.bufferedReader().use { it.readText() } as Any?
            }, SmallSharpAsyncPools.workers)
            SmallSharpTask(fut)
        } catch (ex: Throwable) {
            SmallSharpTask.rejected(ex.message ?: ex.toString())
        }
    }
}";

    private const string AndroidDevInspectorStub =
@"object SmallSharpDevInspector {
    fun connect(hostIp: String = ""10.0.2.2"", port: Int = 5199) {
        System.err.println(""SmallSharpDevInspector: Android stub connect ($hostIp:$port)"")
    }

    fun halt(location: String, file: String, line: Int) {
        System.err.println(""SmallSharpDevInspector: Android stub halt at $location ($file:$line)"")
    }

    fun sendTransition(app: String, msg: String, modelSummary: String) {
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

    private static string EmitAppBuild(string appId) => $@"plugins {{
    id(""com.android.application"")
    id(""org.jetbrains.kotlin.android"")
    id(""org.jetbrains.kotlin.plugin.compose"")
}}

android {{
    namespace = ""com.smallsharp.generated""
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
    debugImplementation(""androidx.compose.ui:ui-tooling"")
}}
";

    private static string EmitManifest(string appId) => $@"<?xml version=""1.0"" encoding=""utf-8""?>
<manifest xmlns:android=""http://schemas.android.com/apk/res/android"">
    <uses-permission android:name=""android.permission.INTERNET"" />
    <application
        android:allowBackup=""true""
        android:label=""@string/app_name""
        android:supportsRtl=""true""
        android:usesCleartextTraffic=""true""
        android:theme=""@android:style/Theme.Material.Light.NoActionBar"">
        <activity
            android:name="".MainActivity""
            android:exported=""true""
            android:windowSoftInputMode=""adjustResize"">
            <intent-filter>
                <action android:name=""android.intent.action.MAIN"" />
                <category android:name=""android.intent.category.LAUNCHER"" />
            </intent-filter>
        </activity>
    </application>
</manifest>
";

    private static string EmitMainActivity(string entryClass, string projectName) => $@"package com.smallsharp.generated

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

class MainActivity : ComponentActivity() {{
    override fun onCreate(savedInstanceState: Bundle?) {{
        super.onCreate(savedInstanceState)
        try {{
            SmallSharpDevInspector.connect(hostIp = intent?.getStringExtra(""inspectorHost"") ?: ""10.0.2.2"")
        }} catch (_: Throwable) {{
        }}
        setContent {{
            MaterialTheme {{
                SmallSharpRoot(entryApp = ""{entryClass}"")
            }}
        }}
    }}
}}

@Composable
fun SmallSharpRoot(entryApp: String) {{
    val app = remember {{ ssCreateMvuApp(entryApp) }}
    if (app == null) {{
        Text(""No MVU app named '$entryApp'"")
        return
    }}
    val store = remember {{ SmallSharpMVUStore(app) }}
    var model by remember {{ mutableStateOf(store.model) }}
    var tree by remember {{ mutableStateOf(store.render()) }}

    DisposableEffect(store) {{
        onDispose {{ store.dispose() }}
    }}

    fun refresh() {{
        model = store.model
        tree = store.render()
    }}

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(Color.White)
    ) {{
        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
        ) {{
            val root = tree
            if (root != null) {{
                RenderWidget(root) {{ refresh() }}
            }}
        }}
        Text(
            text = ""State: "" + ssAsString(model),
            fontSize = 12.sp,
            color = Color(0xFF3A3A3C),
            modifier = Modifier
                .fillMaxWidth()
                .background(Color(0xFFF2F2F7))
                .padding(horizontal = 14.dp, vertical = 8.dp)
        )
    }}
}}

";

    private static string EmitAppFactory(IReadOnlyList<ClassNode> classes)
    {
        var mvuApps = classes
            .Where(c => c.Platform is not (TargetPlatform.iOS or TargetPlatform.macOS or TargetPlatform.Windows) && IsMvu(classes, c))
            .Select(c => c.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var sb = new StringBuilder();
        sb.AppendLine("package com.smallsharp.generated");
        sb.AppendLine();
        sb.AppendLine($"val ssAndroidAvailableApps = listOf({string.Join(", ", mvuApps.Select(a => $"\"{a}\""))})");
        sb.AppendLine();
        sb.AppendLine("fun ssCreateMvuApp(name: String): SmallSharpMVUApp? = when (name) {");
        foreach (var app in mvuApps)
            sb.AppendLine($"    \"{app}\" -> {app}()");
        sb.AppendLine("    else -> null");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string EmitComposeWidgets() => @"package com.smallsharp.generated

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay

@Composable
fun RenderWidget(node: SmallSharpWidget, onChanged: () -> Unit) {
    when (node.kind) {
        ""ScrollView"" -> {
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .verticalScroll(rememberScrollState())
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        ""VerticalStack"", ""Card"", ""Border"" -> {
            val spacing = node.doubleProp(""spacing"", 8.0).dp
            val pad = node.doubleProp(""padding"", 0.0).dp
            val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
            val border = parseComposeColor(node.colorProp(""borderColor"") ?: node.colorProp(""stroke""))
            val defaultRadius = if (node.kind == ""Card"" || node.kind == ""Border"") 10.0 else 0.0
            val radius = node.doubleProp(""cornerRadius"", defaultRadius).dp
            val opacity = node.doubleProp(""opacity"", 1.0).toFloat().coerceIn(0f, 1f)
            val shape = RoundedCornerShape(radius)
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .then(node.boxSize())
                    .alpha(opacity)
                    .then(
                        if (border != null) Modifier.border(
                            width = node.doubleProp(""strokeThickness"", 1.0).dp,
                            color = border,
                            shape = shape
                        ) else Modifier
                    )
                    .background(bg, shape)
                    .padding(pad),
                verticalArrangement = Arrangement.spacedBy(spacing)
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        ""HorizontalStack"" -> {
            val spacing = node.doubleProp(""spacing"", 8.0).dp
            val pad = node.doubleProp(""padding"", 0.0).dp
            val bg = parseComposeColor(node.colorProp(""backgroundColor"")) ?: Color.Transparent
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(bg)
                    .padding(pad),
                horizontalArrangement = Arrangement.spacedBy(spacing),
                verticalAlignment = Alignment.CenterVertically
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        ""Label"" -> {
            val text = node.stringProp(""text"", """")
            val size = node.doubleProp(""fontSize"", 16.0).sp
            val color = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF1C1C1E)
            val bold = node.boolProp(""bold"")
            val italic = node.boolProp(""italic"")
            val pad = node.doubleProp(""padding"", 0.0).dp
            Text(
                text = text,
                fontSize = size,
                color = color,
                fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal,
                fontStyle = if (italic) FontStyle.Italic else FontStyle.Normal,
                modifier = Modifier.padding(pad)
            )
        }
        ""Button"" -> {
            val text = node.stringProp(""text"", ""Button"")
            val bg = parseComposeColor(node.colorProp(""backgroundColor""))
            val fg = parseComposeColor(node.colorProp(""foregroundColor"") ?: node.colorProp(""color""))
                ?: Color(0xFF007AFF)
            val transparent = bg == null || bg.alpha < 0.05f
            val onTap = node.prop(""onTap"")
            val shape = RoundedCornerShape(node.doubleProp(""cornerRadius"", if (transparent) 0.0 else 8.0).dp)
            val pad = node.doubleProp(""padding"", 8.0).dp
            val stretch = node.stringProp(""alignment"").contains(""stretch"")
            val edge = node.dockEdge()
            // Dock slots and stretch alignment fill the space the panel measured.
            // Material's default 24dp content padding wraps ""Left"" inside an 80dp chip.
            val buttonMod = when (edge) {
                ""left"", ""right"" -> Modifier.fillMaxHeight().then(node.boxSize())
                ""top"", ""bottom"" -> Modifier.fillMaxWidth().then(node.boxSize())
                else -> (if (stretch) Modifier.fillMaxSize() else Modifier).then(node.boxSize())
            }
            val label = @Composable {
                Text(
                    text = text,
                    color = fg,
                    maxLines = 1,
                    softWrap = false,
                    overflow = TextOverflow.Ellipsis,
                    textAlign = TextAlign.Center,
                    modifier = Modifier.fillMaxWidth()
                )
            }
            if (transparent) {
                TextButton(
                    onClick = {
                        if (onTap != null) ssCallBlock(onTap)
                        onChanged()
                    },
                    modifier = buttonMod,
                    contentPadding = PaddingValues(pad)
                ) { label() }
            } else {
                Button(
                    onClick = {
                        if (onTap != null) ssCallBlock(onTap)
                        onChanged()
                    },
                    modifier = buttonMod,
                    contentPadding = PaddingValues(pad),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = bg ?: Color(0xFF512BD4),
                        contentColor = fg
                    ),
                    shape = shape
                ) { label() }
            }
        }
        ""TextField"" -> {
            val modelText = node.stringProp(""text"", """")
            val onChange = node.prop(""onChange"")
            val onSubmit = node.prop(""onSubmit"")
            val selectAll = node.boolProp(""selectAllOnFocus"")
            val idleBorder = parseComposeColor(node.colorProp(""borderColor"") ?: node.colorProp(""stroke""))
            val focusBorder = parseComposeColor(node.colorProp(""focusBorderColor""))
            val focusManager = LocalFocusManager.current
            val keyboard = LocalSoftwareKeyboardController.current
            var tfv by remember {
                mutableStateOf(TextFieldValue(modelText, TextRange(modelText.length)))
            }
            var focused by remember { mutableStateOf(false) }
            val activeBorder = if (focused) (focusBorder ?: idleBorder) else idleBorder
            val hideIndicator = activeBorder != null
            // Keep Compose text in sync when MVU model text changes (without clobbering selection).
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
                (e.key == Key.Enter || e.key == Key.NumPadEnter) &&
                    (e.type == KeyEventType.KeyUp || e.type == KeyEventType.KeyDown)
            TextField(
                value = tfv,
                onValueChange = { incoming ->
                    // Soft keyboards / adb sometimes insert '\n' instead of IME Done.
                    if (incoming.text.contains('\n') || incoming.text.contains('\r')) {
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
                placeholder = {
                    val ph = node.stringProp(""placeholder"", """")
                    if (ph.isNotEmpty()) Text(ph)
                },
                singleLine = true,
                keyboardOptions = KeyboardOptions(
                    imeAction = ImeAction.Done,
                    keyboardType = KeyboardType.Text
                ),
                keyboardActions = KeyboardActions(
                    onDone = { fireSubmit() },
                    onGo = { fireSubmit() },
                    onSend = { fireSubmit() },
                    onSearch = { fireSubmit() }
                ),
                // borderColor: idle; focusBorderColor: focused. Hide Material indicator under custom stroke.
                colors = if (hideIndicator) {
                    TextFieldDefaults.colors(
                        focusedIndicatorColor = Color.Transparent,
                        unfocusedIndicatorColor = Color.Transparent,
                        disabledIndicatorColor = Color.Transparent
                    )
                } else {
                    TextFieldDefaults.colors()
                },
                modifier = Modifier
                    .fillMaxWidth()
                    .onFocusChanged { st -> focused = st.isFocused }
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
                                if (focused && focusBorder != null) 3.dp else 2.dp,
                                activeBorder,
                                RoundedCornerShape(8.dp)
                            )
                        else Modifier
                    )
            )
        }
        ""Switch"" -> {
            var on by remember(node) { mutableStateOf(node.boolProp(""isOn"")) }
            val label = node.stringProp(""text"", """")
            val onChange = node.prop(""onChange"")
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (label.isNotEmpty()) {
                    Text(label, modifier = Modifier.padding(end = 8.dp))
                }
                Switch(checked = on, onCheckedChange = {
                    on = it
                    if (onChange != null) ssCallBlock(onChange, it)
                    onChanged()
                })
            }
        }
        ""Spacer"" -> {
            val min = node.doubleProp(""minLength"", 12.0).dp
            Spacer(modifier = Modifier.width(min).height(min))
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
        ""DockPanel"" -> SmallSharpDock(node, onChanged)
        ""Flyout"" -> SmallSharpFlyout(node, onChanged)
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

@Composable
fun SmallSharpFlyout(node: SmallSharpWidget, onChanged: () -> Unit) {
    val isOpen = node.boolProp(""isOpen"")
    val paneWidth = node.doubleProp(""paneWidth"", 250.0).dp
    val pane = node.children.getOrNull(0)
    val detail = node.children.getOrNull(1)
    val onDismiss = node.prop(""onDismiss"")
    val drawerState = rememberDrawerState(initialValue = DrawerValue.Closed)
    // Same race as Avalonia SplitView: the Open-menu tap lands on the scrim as the drawer
    // opens and would immediately dismiss. Arm scrim/gesture dismiss only after open settles.
    var dismissArmed by remember { mutableStateOf(false) }

    LaunchedEffect(isOpen) {
        if (isOpen) {
            dismissArmed = false
            if (drawerState.targetValue != DrawerValue.Open) {
                drawerState.open()
            }
            // Let the opening pointer-up finish before scrim clicks can close.
            delay(50)
            dismissArmed = true
        } else {
            dismissArmed = false
            if (drawerState.targetValue != DrawerValue.Closed) {
                drawerState.close()
            }
        }
    }
    LaunchedEffect(drawerState.currentValue, isOpen, dismissArmed) {
        if (isOpen && dismissArmed && drawerState.currentValue == DrawerValue.Closed) {
            dismissArmed = false
            if (onDismiss != null) {
                ssCallBlock(onDismiss)
                onChanged()
            }
        }
    }

    ModalNavigationDrawer(
        drawerState = drawerState,
        // Scrim close is gated on gesturesEnabled in Material3; keep off until armed.
        gesturesEnabled = isOpen && dismissArmed,
        drawerContent = {
            ModalDrawerSheet(modifier = Modifier.width(paneWidth)) {
                Column(
                    modifier = Modifier
                        .fillMaxHeight()
                        .verticalScroll(rememberScrollState())
                        .background(Color.White)
                ) {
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

private fun SmallSharpWidget.boxSize(): Modifier {
    var m: Modifier = Modifier
    if (prop(""width"") != null) m = m.width(doubleProp(""width"").dp)
    if (prop(""height"") != null) m = m.height(doubleProp(""height"").dp)
    return m
}

private fun SmallSharpWidget.dockEdge(): String? {
    val raw = prop(""dock"") ?: return null
    val name = when (raw) {
        is SmallSharpSymbol -> raw.name
        else -> ssAsString(raw).removePrefix(""#"")
    }.lowercase()
    return when (name) {
        ""top"", ""bottom"", ""left"", ""right"" -> name
        else -> null
    }
}

@Composable
fun SmallSharpDock(node: SmallSharpWidget, onChanged: () -> Unit) {
    val lastFill = node.prop(""lastChildFill"")?.let { ssBool(it) } ?: true
    val gap = node.doubleProp(""spacing"", 0.0)
    val hGap = node.doubleProp(""horizontalSpacing"", if (gap > 0.0) gap else 15.0).dp
    val vGap = node.doubleProp(""verticalSpacing"", if (gap > 0.0) gap else 10.0).dp
    Layout(
        modifier = Modifier.fillMaxWidth().fillMaxHeight().then(node.boxSize()),
        content = {
            node.children.forEach { child -> RenderWidget(child, onChanged) }
        }
    ) { measurables, constraints ->
        val hGapPx = hGap.roundToPx()
        val vGapPx = vGap.roundToPx()
        val maxW = if (constraints.hasBoundedWidth) constraints.maxWidth else constraints.minWidth
        val maxH = if (constraints.hasBoundedHeight) constraints.maxHeight else constraints.minHeight
        var left = 0
        var top = 0
        var right = maxW.coerceAtLeast(0)
        var bottom = maxH.coerceAtLeast(0)
        val positions = ArrayList<Triple<androidx.compose.ui.layout.Placeable, Int, Int>>(measurables.size)
        measurables.forEachIndexed { index, measurable ->
            val child = node.children.getOrNull(index)
            val edge = child?.dockEdge()
            val remainW = (right - left).coerceAtLeast(0)
            val remainH = (bottom - top).coerceAtLeast(0)
            val isLast = index == measurables.lastIndex
            val childConstraints = when (edge) {
                ""top"", ""bottom"" -> {
                    // An explicit height wins. Otherwise wrap the content; do not
                    // hand the whole remainder to the first top or bottom chip.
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
                    val w = fixedW ?: remainW
                    Constraints(
                        minWidth = w,
                        maxWidth = w,
                        minHeight = remainH,
                        maxHeight = remainH
                    )
                }
                else -> if (isLast && lastFill) {
                    Constraints.fixed(remainW, remainH)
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
                    // Gap sits above the bar, matching Avalonia's bottom margin.
                    bottom -= placeable.height
                    positions.add(Triple(placeable, left, bottom.coerceAtLeast(top)))
                    bottom -= vGapPx
                }
                ""left"" -> {
                    positions.add(Triple(placeable, left, top))
                    left += placeable.width + hGapPx
                }
                ""right"" -> {
                    // Gap sits to the left of the bar, between it and the center.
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
        layout(maxW.coerceAtLeast(0), maxH.coerceAtLeast(0)) {
            positions.forEach { (placeable, x, y) -> placeable.placeRelative(x, y) }
        }
    }
}

private fun Any?.dpSizePx(scope: androidx.compose.ui.layout.MeasureScope): Int {
    val dp = ssDouble(this).dp
    return with(scope) { dp.roundToPx() }
}

private fun parseComposeColor(color: SmallSharpColor?): Color? {
    if (color == null) return null
    val a = ((color.argb ushr 24) and 0xFF).toInt()
    val r = ((color.argb ushr 16) and 0xFF).toInt()
    val g = ((color.argb ushr 8) and 0xFF).toInt()
    val b = (color.argb and 0xFF).toInt()
    return Color(red = r / 255f, green = g / 255f, blue = b / 255f, alpha = a / 255f)
}
";

    private static void WriteGradleWrapper(string androidDir)
    {
        // Use system gradle to bootstrap; also write a thin gradlew that prefers `gradle`.
        var gradlew = Path.Combine(androidDir, "gradlew");
        var script = @"#!/bin/sh
DIR=""$(cd ""$(dirname ""$0"")"" && pwd)""
if command -v gradle >/dev/null 2>&1; then
  exec gradle -p ""$DIR"" ""$@""
fi
echo ""gradle not found on PATH"" >&2
exit 1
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
