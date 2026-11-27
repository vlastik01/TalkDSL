import SwiftUI

@main
struct SmallSharpIOSApp: App {
    var body: some Scene {
        WindowGroup {
            SmallSharpIOSRoot(entryApp: "BehaviorsEffectsMauiApp")
        }
    }
}

struct SmallSharpIOSRoot: View {
    let entryApp: String
    @State private var refreshTick = 0

    var body: some View {
        VStack(spacing: 0) {
            if let app = ssCreateMvuApp(entryApp) {
                let store = IOSMvuBox(app: app)
                let _ = refreshTick
                let tree = store.render()
                ScrollView {
                    if let tree {
                        IOSRenderWidget(node: tree) {
                            refreshTick += 1
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
                Text("State: \\(ssAsString(store.model))")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(8)
                    .background(Color(red: 0.95, green: 0.95, blue: 0.97))
            } else {
                Text("No MVU app named '\\(entryApp)'")
            }
        }
    }
}

final class IOSMvuBox {
    let app: SmallSharpMVUApp
    private(set) var model: Any?
    init(app: SmallSharpMVUApp) {
        self.app = app
        let (m, _) = SmallSharpTransition.unwrap(app.initModel())
        self.model = m
    }
    func dispatch(_ msg: Any?) {
        let (next, _) = SmallSharpTransition.unwrap(app.update(msg, model: model))
        model = next
    }
    func render() -> SmallSharpWidget? {
        let d: (Any?) -> Any? = { msg in
            self.dispatch(msg)
            return nil
        }
        return app.view(model, dispatch: d) as? SmallSharpWidget
    }
}

struct IOSRenderWidget: View {
    let node: SmallSharpWidget
    let onChanged: () -> Void

    var body: some View {
        switch node.kind {
        case "VerticalStack", "Card":
            VStack(alignment: .leading, spacing: CGFloat(node.doubleProp("spacing", 8))) {
                ForEach(Array(node.children.enumerated()), id: \\.offset) { _, child in
                    IOSRenderWidget(node: child, onChanged: onChanged)
                }
            }
            .padding(CGFloat(node.doubleProp("padding", 0)))
        case "HorizontalStack":
            HStack(alignment: .center, spacing: CGFloat(node.doubleProp("spacing", 8))) {
                ForEach(Array(node.children.enumerated()), id: \\.offset) { _, child in
                    IOSRenderWidget(node: child, onChanged: onChanged)
                }
            }
            .padding(CGFloat(node.doubleProp("padding", 0)))
        case "Label":
            Text(node.stringProp("text", ""))
                .font(.system(size: CGFloat(node.doubleProp("fontSize", 16)),
                              weight: node.boolProp("bold") ? .bold : .regular))
                .padding(CGFloat(node.doubleProp("padding", 0)))
        case "Button":
            Button(node.stringProp("text", "Button")) {
                _ = ssCallBlock(node.prop("onTap"))
                onChanged()
            }
            .padding(CGFloat(node.doubleProp("padding", 8)))
        case "ListView":
            let items = (node.prop("items") as? [Any?]) ?? []
            let selected = ssAsString(node.prop("selectedItem"))
            VStack(spacing: 0) {
                ForEach(Array(items.enumerated()), id: \\.offset) { idx, item in
                    let label = ssAsString(item)
                    Button {
                        _ = ssCallBlock(node.prop("onSelect") ?? node.prop("onTap"), item)
                        onChanged()
                    } label: {
                        Text(label)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(.horizontal, 16)
                            .padding(.vertical, 12)
                            .background(label == selected ? Color(white: 0.85) : Color.white)
                    }
                    if idx != items.count - 1 {
                        Divider()
                    }
                }
            }
            .overlay(RoundedRectangle(cornerRadius: 0).stroke(Color.gray.opacity(0.4)))
        case "Flyout":
            // Compact phone: show detail; flyout content available via Open menu toggles in the tree.
            if node.children.count > 1 {
                IOSRenderWidget(node: node.children[1], onChanged: onChanged)
            } else {
                Text("Flyout")
            }
        default:
            Text("[\\(node.kind)]")
                .foregroundStyle(.secondary)
        }
    }
}
