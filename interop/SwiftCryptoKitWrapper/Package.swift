// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "SwiftCryptoKitWrapper",
    platforms: [.iOS(.v16), .macOS(.v13)],
    products: [
        .library(name: "SwiftCryptoKitWrapper", targets: ["SwiftCryptoKitWrapper"])
    ],
    targets: [
        .target(name: "SwiftCryptoKitWrapper")
    ]
)
