// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "MauiSamplesSmallSharp",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "MauiSamplesSmallSharp", targets: ["MauiSamplesSmallSharp"])],
    dependencies: [
    ],
    targets: [
        .executableTarget(
            name: "MauiSamplesSmallSharp",
            dependencies: [],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["MauiSamplesSmallSharp.swift", "main.swift"]
        )
    ]
)
