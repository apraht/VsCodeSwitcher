// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "VSCodeSwitcher",
    platforms: [.macOS(.v13)],
    products: [.executable(name: "VSCodeSwitcher", targets: ["SwitcherApp"])],
    targets: [
        .target(name: "SwitcherCore", resources: [.process("Resources")]),
        .executableTarget(name: "SwitcherApp", dependencies: ["SwitcherCore"]),
        .testTarget(name: "SwitcherCoreTests", dependencies: ["SwitcherCore"])
    ]
)
