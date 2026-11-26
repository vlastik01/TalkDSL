// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "FlyoutShellMaui",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "FlyoutShellMaui", targets: ["FlyoutShellMaui"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "FlyoutShellMaui",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["FlyoutShellMaui.swift", "main.swift"]
        )
    ]
)
