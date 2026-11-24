// Auto-generated SmallSharp Swift Executable Entry Point
import Foundation
#if canImport(SwiftUI)
import SwiftUI
#endif
#if canImport(AppKit)
import AppKit
#endif

let ssAvailableApps: [String] = ["CounterApp", "TodoApp", "MyCounterApp", "AsyncDemoApp", "AsyncTimerApp"]

func ssCreateMvuApp(_ name: String) -> SmallSharpMVUApp? {
    switch name {
    case "CounterApp": return CounterApp()
    case "TodoApp": return TodoApp()
    case "MyCounterApp": return MyCounterApp()
    case "AsyncDemoApp": return AsyncDemoApp()
    case "AsyncTimerApp": return AsyncTimerApp()
    default: return nil
    }
}

func ssFindLastButton(_ node: SmallSharpWidget?) -> SmallSharpWidget? {
    guard let node else { return nil }
    var found: SmallSharpWidget? = node.kind == "Button" ? node : nil
    for child in node.children {
        if let b = ssFindLastButton(child) { found = b }
    }
    return found
}

func ssRunSmokeTest(_ appName: String) {
    if let app = ssCreateMvuApp(appName) {
        var (model, _) = SmallSharpTransition.unwrap(app.initModel())
        let dispatch: (Any?) -> Any? = { msg in
            let (nextModel, _) = SmallSharpTransition.unwrap(app.update(msg, model: model))
            model = nextModel
            return nil
        }
        let tree = app.view(model, dispatch: dispatch) as? SmallSharpWidget
        print("[Swift:\(appName)] init=\(ssAsString(model)) root=\(ssAsString(tree))")
        if let btn = ssFindLastButton(tree) {
            _ = ssCallBlock(btn.props["onTap"] ?? nil)
            print("[Swift:\(appName)] after tap=\(ssAsString(model))")
        }
    }
    let checkout = CheckoutService()
    let receipt = checkout.processOrderAmount(100, taxRate: 0.08, userId: "swift-user")
    let sealed = checkout.sealSessionToken("tok-123")
    print("[Swift:CheckoutService] total=\(ssAsString(checkout.lastTotal)) receipt=\(ssAsString(receipt)) sealed=\(ssAsString(sealed))")
}

let cliArgs = Array(CommandLine.arguments.dropFirst())
let selectedApp = cliArgs.first(where: { !$0.hasPrefix("--") }) ?? "CheckoutService"
let smokeTest = cliArgs.contains("--smoke-test") || cliArgs.contains("--headless")

if smokeTest || ssCreateMvuApp(selectedApp) == nil {
    ssRunSmokeTest(selectedApp)
} else {
#if canImport(AppKit) && canImport(SwiftUI)
    struct SmallSharpLauncherView: View {
        @State private var currentName: String
        init(initial: String) { _currentName = State(initialValue: initial) }
        var body: some View {
            VStack(spacing: 12) {
                if ssAvailableApps.count > 1 {
                    Picker("App", selection: $currentName) {
                        ForEach(ssAvailableApps, id: \.self) { name in Text(name).tag(name) }
                    }
                    .pickerStyle(.segmented)
                    .padding(.horizontal)
                }
                if let app = ssCreateMvuApp(currentName) {
                    SmallSharpMVUHostView(app: app).id(currentName)
                }
            }
            .padding(20)
            .frame(minWidth: 480, minHeight: 360)
        }
    }

    final class SmallSharpAppDelegate: NSObject, NSApplicationDelegate {
        var window: NSWindow?
        func applicationDidFinishLaunching(_ notification: Notification) {
            let win = NSWindow(
                contentRect: NSRect(x: 0, y: 0, width: 640, height: 480),
                styleMask: [.titled, .closable, .miniaturizable, .resizable],
                backing: .buffered,
                defer: false)
            win.title = "CheckoutSuite — Native SwiftUI (\(selectedApp))"
            win.contentView = NSHostingView(rootView: SmallSharpLauncherView(initial: selectedApp))
            win.center()
            win.makeKeyAndOrderFront(nil)
            self.window = win
            NSApp.activate(ignoringOtherApps: true)
        }
        func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
    }

    let app = NSApplication.shared
    let delegate = SmallSharpAppDelegate()
    app.setActivationPolicy(.regular)
    app.delegate = delegate
    app.run()
#else
    ssRunSmokeTest(selectedApp)
#endif
}
