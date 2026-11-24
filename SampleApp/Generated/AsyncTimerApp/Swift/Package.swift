// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "AsyncTimerApp",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "AsyncTimerApp", targets: ["AsyncTimerApp"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "AsyncTimerApp",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["AsyncTimerApp.swift", "main.swift"]
        )
    ]
)
