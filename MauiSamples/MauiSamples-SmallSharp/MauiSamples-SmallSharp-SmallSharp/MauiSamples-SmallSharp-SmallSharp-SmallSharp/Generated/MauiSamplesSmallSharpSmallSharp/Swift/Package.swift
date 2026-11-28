// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "MauiSamplesSmallSharpSmallSharp",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "MauiSamplesSmallSharpSmallSharp", targets: ["MauiSamplesSmallSharpSmallSharp"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "MauiSamplesSmallSharpSmallSharp",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["MauiSamplesSmallSharpSmallSharp.swift", "main.swift"]
        )
    ]
)
