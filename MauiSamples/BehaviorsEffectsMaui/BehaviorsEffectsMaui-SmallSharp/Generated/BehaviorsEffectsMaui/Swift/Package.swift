// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "BehaviorsEffectsMaui",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "BehaviorsEffectsMaui", targets: ["BehaviorsEffectsMaui"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "BehaviorsEffectsMaui",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["BehaviorsEffectsMaui.swift", "main.swift"]
        )
    ]
)
