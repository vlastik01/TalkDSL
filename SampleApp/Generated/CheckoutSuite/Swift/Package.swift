// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "CheckoutSuite",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.executable(name: "CheckoutSuite", targets: ["CheckoutSuite"])],
    dependencies: [
        .package(path: "../../../../interop/SwiftCryptoKitWrapper"),
    ],
    targets: [
        .executableTarget(
            name: "CheckoutSuite",
            dependencies: ["SwiftCryptoKitWrapper"],
            path: ".",
            exclude: ["Package.swift"],
            sources: ["CheckoutSuite.swift", "main.swift"]
        )
    ]
)
