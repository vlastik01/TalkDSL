import SwiftUI

// CounterMobileApp
@main
struct TalkDSLIOSApp: App {
    var body: some Scene {
        WindowGroup {
            if let app = ssCreateMvuApp("CounterApp") {
                TalkDSLMVUHostView(app: app)
            } else {
                Text("No MVU app named 'CounterApp'")
            }
        }
    }
}

func ssCreateMvuApp(_ name: String) -> TalkDSLMVUApp? {
    switch name {
    case "CounterApp": return CounterApp()
    default: return nil
    }
}
