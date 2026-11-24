// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "AsyncDemoApp",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "AsyncDemoApp", targets: ["AsyncDemoApp"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "AsyncDemoApp",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["AsyncDemoApp.swift", "main.swift"]
        )
    ]
)
