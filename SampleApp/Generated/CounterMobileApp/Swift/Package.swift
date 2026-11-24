// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "CounterMobileApp",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "CounterMobileApp", targets: ["CounterMobileApp"])],
    dependencies: [
        .package(path: "../../../../interop/SwiftCryptoKitWrapper"),
    ],
    targets: [
        .executableTarget(
            name: "CounterMobileApp",
            dependencies: ["SwiftCryptoKitWrapper"],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["CounterMobileApp.swift", "main.swift"]
        )
    ]
)
