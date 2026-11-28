// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "Behaviors",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "Behaviors", targets: ["Behaviors"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "Behaviors",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["Behaviors.swift", "main.swift"]
        )
    ]
)
