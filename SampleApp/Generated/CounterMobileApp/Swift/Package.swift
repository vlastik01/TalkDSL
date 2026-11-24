// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "CounterMobileApp",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.library(name: "CounterMobileApp", targets: ["CounterMobileApp"])],
    dependencies: [
        .package(path: "../interop/SwiftCryptoKitWrapper"),
    ],
    targets: [
        .target(
            name: "CounterMobileApp",
            dependencies: ["SwiftCryptoKitWrapper"]
        )
    ]
)
