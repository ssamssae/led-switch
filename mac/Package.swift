// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "LEDSwitch",
    platforms: [.macOS(.v13)],
    products: [.executable(name: "LEDSwitch", targets: ["LEDSwitch"])],
    targets: [
        .target(name: "LEDCore", path: "Sources/LEDCore"),
        .executableTarget(name: "LEDSwitch", dependencies: ["LEDCore"], path: "Sources/LEDSwitch"),
        .testTarget(name: "LEDSwitchTests", dependencies: ["LEDCore"], path: "Tests/LEDSwitchTests"),
    ]
)
