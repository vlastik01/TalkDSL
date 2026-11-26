// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "SimpleFlyoutMaui",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "SimpleFlyoutMaui", targets: ["SimpleFlyoutMaui"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "SimpleFlyoutMaui",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["SimpleFlyoutMaui.swift", "main.swift"]
        )
    ]
)
