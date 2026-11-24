// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "CheckoutSuite",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [.library(name: "CheckoutSuite", targets: ["CheckoutSuite"])],
    dependencies: [
        .package(path: "../interop/SwiftCryptoKitWrapper"),
    ],
    targets: [
        .target(
            name: "CheckoutSuite",
            dependencies: ["SwiftCryptoKitWrapper"]
        )
    ]
)
