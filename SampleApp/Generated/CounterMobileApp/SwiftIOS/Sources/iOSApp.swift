import SwiftUI

// CounterMobileApp
@main
struct TalkDSLIOSApp: App {
    var body: some Scene {
        WindowGroup {
            TalkDSLLivePhone(entryClass: "CounterApp")
        }
    }
}

func ssCreateMvuApp(_ name: String) -> TalkDSLMVUApp? {
    switch name {
    case "CounterApp": return CounterApp()
    default: return nil
    }
}

/// Draws the interpreter's current widget tree. Taps go back to the desktop over the inspector socket.
struct TalkDSLLivePhone: View {
    let entryClass: String
    @StateObject private var session = TalkDSLLiveSession()

    var body: some View {
        Group {
            if let root = session.root {
                TalkDSLLiveNodeView(node: root, session: session)
            } else if let app = ssCreateMvuApp(entryClass) {
                TalkDSLMVUHostView(app: app)
            } else {
                Text("No MVU app named '\(entryClass)'")
            }
        }
        .onAppear { session.connect() }
    }
}

final class TalkDSLLiveSession: ObservableObject {
    @Published var root: [String: Any]?
    private var task: URLSessionWebSocketTask?

    func connect() {
        let host = ProcessInfo.processInfo.environment["TALKDSL_INSPECTOR_HOST"] ?? "127.0.0.1"
        guard let url = URL(string: "ws://\(host):5199/inspector/") else { return }
        task = URLSession.shared.webSocketTask(with: url)
        task?.resume()
        let hello = "{\"event\":\"hello\"}"
        task?.send(.string(hello)) { _ in }
        receive()
    }

    private func receive() {
        task?.receive { [weak self] result in
            guard let self else { return }
            if case .success(let message) = result, case .string(let text) = message {
                self.absorb(text)
            }
            self.receive()
        }
    }

    private func absorb(_ text: String) {
        guard let data = text.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let command = obj["command"] as? String else { return }
        DispatchQueue.main.async {
            if command == "scene" {
                self.root = obj["root"] as? [String: Any]
            } else if command == "release" {
                self.root = nil
            }
        }
    }

    func sendDispatch(msg: String?, type: String?, value: String?) {
        var payload: [String: String] = ["event": "dispatch"]
        if let type {
            payload["type"] = type
            payload["value"] = value ?? ""
        } else if let msg {
            payload["msg"] = msg
        }
        guard let data = try? JSONSerialization.data(withJSONObject: payload),
              let text = String(data: data, encoding: .utf8) else { return }
        task?.send(.string(text)) { _ in }
    }
}

struct TalkDSLLiveNodeView: View {
    let node: [String: Any]
    let session: TalkDSLLiveSession

    var body: some View {
        let kind = node["kind"] as? String ?? ""
        let children = node["children"] as? [[String: Any]] ?? []
        switch kind {
        case "HorizontalStack":
            HStack { nodes(children) }
        case "Button", "RaisedButton":
            Button(node["text"] as? String ?? "") {
                if let msg = node["onTap"] as? String { session.sendDispatch(msg: msg, type: nil, value: nil) }
            }
        case "TextField", "SearchBar":
            TalkDSLLiveField(node: node, session: session)
        case "Label":
            Text(node["text"] as? String ?? "")
        case "ListView":
            TalkDSLLiveList(node: node, session: session)
        default:
            VStack(alignment: .leading, spacing: 8) { nodes(children) }
        }
    }

    @ViewBuilder
    private func nodes(_ children: [[String: Any]]) -> some View {
        ForEach(Array(children.enumerated()), id: \.offset) { _, child in
            TalkDSLLiveNodeView(node: child, session: session)
        }
    }
}

private struct TalkDSLLiveList: View {
    let node: [String: Any]
    let session: TalkDSLLiveSession

    var body: some View {
        let items = node["items"] as? [String] ?? []
        VStack(alignment: .leading) {
            ForEach(Array(items.enumerated()), id: \.offset) { _, item in
                Button(item) {
                    if let type = node["onSelect"] as? String {
                        session.sendDispatch(msg: nil, type: type, value: item)
                    }
                }
            }
        }
    }
}

private struct TalkDSLLiveField: View {
    let node: [String: Any]
    let session: TalkDSLLiveSession
    @State private var text: String = ""

    var body: some View {
        TextField(node["placeholder"] as? String ?? "", text: $text)
            .onAppear { text = node["text"] as? String ?? "" }
            .onChange(of: text) { value in
                if let type = node["onChange"] as? String {
                    session.sendDispatch(msg: nil, type: type, value: value)
                }
            }
    }
}