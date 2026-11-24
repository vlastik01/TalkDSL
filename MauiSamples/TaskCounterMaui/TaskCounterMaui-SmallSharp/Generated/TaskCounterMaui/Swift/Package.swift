// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "TaskCounterMaui",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "TaskCounterMaui", targets: ["TaskCounterMaui"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "TaskCounterMaui",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["TaskCounterMaui.swift", "main.swift"]
        )
    ]
)
