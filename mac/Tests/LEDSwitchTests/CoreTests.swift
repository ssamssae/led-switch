import Darwin
import Foundation
import LEDCore
import XCTest

final class PlannerTests: XCTestCase {
    func testOffModeWins() {
        let device = Device(index: 0, name: "Mouse", active: 1, modes: [
            Mode(index: 0, name: "Off"),
            Mode(index: 1, name: "Static", colorMode: .modeSpecific, colors: [RGB(1, 2, 3)]),
        ])
        let action = Planner.off(device)
        XCTAssertEqual(action.reason, "off-mode")
        XCTAssertEqual(action.modeIndex, 0)
    }

    func testDirectBlackWhenNoOff() {
        let device = Device(index: 0, name: "Mouse", modes: [
            Mode(index: 0, name: "Direct", colorMode: .perLed),
        ], leds: [RGB.white, RGB.white])
        let action = Planner.off(device)
        XCTAssertEqual(action.reason, "direct-black")
        XCTAssertEqual(action.color, .black)
        XCTAssertEqual(action.restoreLeds, [.black, .black])
    }

    func testCaptureDoesNotTrustOffOrBlack() {
        let off = Device(index: 0, name: "Mouse", active: 0, modes: [Mode(index: 0, name: "Off")])
        XCTAssertFalse(Planner.capture(off).trusted)
        let black = Device(index: 0, name: "Mouse", active: 0, modes: [
            Mode(index: 0, name: "Static", colorMode: .modeSpecific, colors: [.black]),
        ])
        XCTAssertFalse(Planner.capture(black).trusted)
    }

    func testOnRestoresTrustedOriginal() {
        let device = Device(index: 0, name: "Mouse", modes: [
            Mode(index: 0, name: "Off"),
            Mode(index: 1, name: "Static", flags: .brightness, brightnessMin: 0, brightnessMax: 100, colorMode: .modeSpecific, colors: [.black]),
        ])
        let original = Original(modeName: "Static", modeColors: [RGB(9, 8, 7)], ledColors: [], speed: 3, brightness: 40, direction: 1, trusted: true)
        let action = Planner.on(device, original: original)
        XCTAssertEqual(action.reason, "original")
        XCTAssertEqual(action.modeIndex, 1)
        XCTAssertEqual(action.restoreModeColors, [RGB(9, 8, 7)])
        XCTAssertEqual(action.brightness, 40)
    }

    func testStartupLeavesForeignProcessAlone() {
        XCTAssertEqual(startupAction(foreignRunning: true, foreignPortOpen: true), .adopt)
        XCTAssertEqual(startupAction(foreignRunning: true, foreignPortOpen: false), .refuse)
        XCTAssertEqual(startupAction(foreignRunning: false, foreignPortOpen: false), .launch)
        XCTAssertEqual(startupAction(foreignRunning: false, foreignPortOpen: true), .adopt)
    }

    func testKeysIgnoreDevSrvsIDAndKeepSavedState() {
        func list(_ id: String) -> [Device] {
            [
                Device(index: 0, name: "Razer Mouse", serial: "SN 1", location: "HID: DevSrvsID:\(id)", kind: 6),
                Device(index: 1, name: "Pad", serial: "  ", location: "HID: DevSrvsID:\(id)9", kind: 6),
            ]
        }
        let first = assignKeys(list("10"))
        let second = assignKeys(list("99"))
        XCTAssertEqual(first, second)
        XCTAssertEqual(first, ["6|RazerMouse|SN1", "6|Pad|#1"])
        XCTAssertFalse(first.joined().contains("DevSrvsID"))
        var saved = SavedState()
        saved.excluded = [first[0]]
        saved.originals[first[1]] = Original(modeName: "Static", modeColors: [.white], ledColors: [], speed: 1, brightness: 2, direction: 0, trusted: true)
        XCTAssertTrue(saved.excluded.contains(second[0]))
        XCTAssertEqual(saved.originals[second[1]]?.modeName, "Static")
    }

    func testDisplayUsesSavedApplyAndUnknownBlack() {
        let device = Device(index: 0, name: "Mouse", active: 0, modes: [
            Mode(index: 0, name: "Direct", colorMode: .perLed),
        ], leds: [.black])
        XCTAssertEqual(lightDisplay(device: device, saved: .on, appliedThisRun: nil), .on)
        XCTAssertEqual(lightDisplay(device: device, saved: nil, appliedThisRun: nil), .unknown)
        XCTAssertEqual(lightDisplay(device: device, saved: .off, appliedThisRun: .on), .on)
        let off = Device(index: 0, name: "Mouse", active: 0, modes: [Mode(index: 0, name: "Off")])
        XCTAssertEqual(lightDisplay(device: off, saved: nil, appliedThisRun: nil), .off)
    }

    func testFailureStaysFailedAndNamesDevices() {
        XCTAssertEqual(presentedPhase(requested: .ready, listFailed: true, deviceCount: 0), .failed)
        XCTAssertEqual(presentedPhase(requested: .ready, listFailed: false, deviceCount: 0), .empty)
        XCTAssertEqual(presentedPhase(requested: .foreign, listFailed: false, deviceCount: 0), .foreign)
        let names = problemNames([
            DeviceResult(key: "a", name: "Mouse", outcome: "failed", reason: "verify-failed"),
            DeviceResult(key: "b", name: "Pad", outcome: "done", reason: "off-mode"),
            DeviceResult(key: "c", name: "Strip", outcome: "notPossible", reason: "no-off-mode"),
        ])
        XCTAssertEqual(names, ["Mouse", "Strip"])
        XCTAssertFalse(actionsEnabled(phase: .failed, busy: false))
        XCTAssertFalse(actionsEnabled(phase: .foreign, busy: false))
        XCTAssertTrue(actionsEnabled(phase: .ready, busy: false))
    }

    func testForeignPathAndOrphanDecision() {
        let bundle = "/Apps/LED Switch.app"
        let inside = bundle + "/Contents/Resources/OpenRGB/arm64/OpenRGB.app/Contents/MacOS/OpenRGB"
        XCTAssertTrue(isForeignOpenRGB(executablePath: "/tmp/OpenRGB", ownBundlePath: bundle))
        XCTAssertFalse(isForeignOpenRGB(executablePath: inside, ownBundlePath: bundle))
        XCTAssertFalse(isForeignOpenRGB(executablePath: "/usr/bin/ls", ownBundlePath: bundle))
        XCTAssertTrue(foreignOpenRGBRunning(paths: ["/usr/bin/ls", "/opt/OpenRGB"], ownBundlePath: bundle))
        XCTAssertTrue(shouldReapOrphan(owner: ProcessSnap(pid: 5, ppid: 1, path: inside), bundlePath: bundle))
        XCTAssertFalse(shouldReapOrphan(owner: ProcessSnap(pid: 5, ppid: 40, path: inside), bundlePath: bundle))
        XCTAssertFalse(shouldReapOrphan(owner: ProcessSnap(pid: 5, ppid: 1, path: "/tmp/OpenRGB"), bundlePath: bundle))
        XCTAssertFalse(shouldReapOrphan(owner: ProcessSnap(pid: 5, ppid: 1, path: bundle + "/Contents/MacOS/LEDSwitch"), bundlePath: bundle))
        let nfc = "/Apps/LED 스위치.app"
        let decomposed = nfc.decomposedStringWithCanonicalMapping + "/Contents/Resources/OpenRGB/arm64/OpenRGB.app/Contents/MacOS/OpenRGB"
        XCTAssertFalse(isForeignOpenRGB(executablePath: decomposed, ownBundlePath: nfc))
        XCTAssertTrue(shouldReapOrphan(owner: ProcessSnap(pid: 7, ppid: 1, path: decomposed), bundlePath: nfc))
    }

    func testProcessListSeesThisProcess() {
        let pid = ProcessInfo.processInfo.processIdentifier
        let path = executablePath(pid)
        XCTAssertNotNil(path)
        XCTAssertFalse(path?.isEmpty ?? true)
        XCTAssertGreaterThan(parentPid(pid) ?? 0, 0)
        XCTAssertTrue(executablePaths().contains(path ?? ""))
    }

    func testProcessListIncludesLaunchd() {
        XCTAssertEqual(executablePath(1), "/sbin/launchd")
        XCTAssertTrue(executablePaths().contains("/sbin/launchd"))
    }

    func testLoginLaunchDescriptors() {
        let open = NSAppleEventDescriptor(eventClass: AEEventClass(0x61657674), eventID: AEEventID(0x6F617070), targetDescriptor: nil, returnID: -1, transactionID: 0)
        XCTAssertFalse(launchedAtLogin(event: open))
        open.setParam(NSAppleEventDescriptor(boolean: true), forKeyword: AEKeyword(0x6C676974))
        XCTAssertTrue(launchedAtLogin(event: open))

        let prop = NSAppleEventDescriptor(eventClass: AEEventClass(0x61657674), eventID: AEEventID(0x6F617070), targetDescriptor: nil, returnID: -1, transactionID: 0)
        prop.setParam(NSAppleEventDescriptor(enumCode: OSType(0x6C676974)), forKeyword: AEKeyword(0x70726474))
        XCTAssertTrue(launchedAtLogin(event: prop))
        prop.setParam(NSAppleEventDescriptor(enumCode: OSType(0x6F746865)), forKeyword: AEKeyword(0x70726474))
        XCTAssertFalse(launchedAtLogin(event: prop))

        let other = NSAppleEventDescriptor(eventClass: AEEventClass(0x61657674), eventID: AEEventID(0x6F646F63), targetDescriptor: nil, returnID: -1, transactionID: 0)
        other.setParam(NSAppleEventDescriptor(boolean: true), forKeyword: AEKeyword(0x6C676974))
        XCTAssertFalse(launchedAtLogin(event: other))
    }

    func testSavedStateLoadsWithoutApplied() throws {
        let json = #"{"power":"off","loginOff":false,"excluded":["6|Mouse|SN"],"originals":{}}"#
        let state = try JSONDecoder().decode(SavedState.self, from: Data(json.utf8))
        XCTAssertEqual(state.power, .off)
        XCTAssertEqual(state.excluded, ["6|Mouse|SN"])
        XCTAssertTrue(state.applied.isEmpty)
        XCTAssertEqual(try JSONDecoder().decode(SavedState.self, from: JSONEncoder().encode(state)).excluded, ["6|Mouse|SN"])
    }

    func testEmptyAndFailureBanners() {
        XCTAssertEqual(banner(deviceCount: 0, phase: .ready), .empty)
        XCTAssertEqual(banner(deviceCount: 2, phase: .ready), .ready)
        XCTAssertEqual(banner(deviceCount: 0, phase: .failed), .failed)
        XCTAssertEqual(banner(deviceCount: 0, phase: .foreign), .foreign)
    }
}

final class ServerTests: XCTestCase {
    func testMissingBinary() {
        XCTAssertThrowsError(try OwnedServer.launch(executable: URL(fileURLWithPath: "/no/such/ledswitch-binary"), port: freePort(), configDirectory: temp(), timeout: 1)) { error in
            XCTAssertEqual(error as? ServerError, .missingBinary)
        }
    }

    func testServerExitsImmediately() {
        XCTAssertThrowsError(try OwnedServer.launch(executable: URL(fileURLWithPath: "/usr/bin/false"), port: freePort(), configDirectory: temp(), timeout: 2)) { error in
            XCTAssertEqual(error as? ServerError, .serverExited)
        }
    }

    func testStopDuringLaunchKillsProcess() throws {
        let script = temp().appendingPathComponent("sleep.sh")
        try "#!/bin/sh\nsleep 30\n".write(to: script, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
        var pid: Int32 = -1
        XCTAssertThrowsError(try OwnedServer.launch(executable: script, port: freePort(), configDirectory: temp(), timeout: 2) { owned in
            pid = owned.processIdentifier
            owned.stop()
        }) { error in
            XCTAssertEqual(error as? ServerError, .serverExited)
        }
        XCTAssertGreaterThan(pid, 0)
        XCTAssertNotEqual(kill(pid, 0), 0)
    }

    func testPortInUseDoesNotStart() throws {
        let marker = temp().appendingPathComponent("started")
        let script = temp().appendingPathComponent("mark.sh")
        try "#!/bin/sh\ntouch \(marker.path)\nsleep 30\n".write(to: script, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
        let port = try boundPort()
        XCTAssertThrowsError(try OwnedServer.launch(executable: script, port: port, configDirectory: temp(), timeout: 2)) { error in
            XCTAssertEqual(error as? ServerError, .portInUse)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path))
    }

    func testNextPortAfterServerExit() throws {
        let first = freePort()
        var second = freePort()
        if second == first { second = freePort() }
        XCTAssertNotEqual(first, second)
        let dir = temp()
        let script = try listenerScript(dir: dir, failPort: first)
        var pids: [Int32] = []
        defer { for pid in pids { kill(pid, SIGKILL) } }
        let owned = try launchAcrossPorts(executable: script, ports: [first, second], configDirectory: dir, timeout: 15, isClosed: { false }) { started in
            pids.append(started.processIdentifier)
        }
        defer { owned.stop() }
        XCTAssertEqual(owned.port, second)
        XCTAssertTrue(portOpen(owned.port, timeout: 0.5))
    }

    func testNextPortAfterPortInUse() throws {
        let held = try HeldPort()
        defer { held.close() }
        let next = freePort()
        XCTAssertNotEqual(held.port, next)
        let dir = temp()
        let script = try listenerScript(dir: dir, failPort: nil)
        var pids: [Int32] = []
        defer { for pid in pids { kill(pid, SIGKILL) } }
        let owned = try launchAcrossPorts(executable: script, ports: [held.port, next], configDirectory: dir, timeout: 15, isClosed: { false }) { started in
            pids.append(started.processIdentifier)
        }
        defer { owned.stop() }
        XCTAssertEqual(owned.port, next)
        XCTAssertFalse(pids.isEmpty)
    }

    func testNoNextPortWhenClosed() throws {
        let held = try HeldPort()
        defer { held.close() }
        let next = freePort()
        let dir = temp()
        let marker = dir.appendingPathComponent("ran")
        let script = dir.appendingPathComponent("mark.sh")
        try "#!/bin/sh\ntouch '\(marker.path)'\nsleep 30\n".write(to: script, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
        var checks = 0
        XCTAssertThrowsError(try launchAcrossPorts(executable: script, ports: [held.port, next], configDirectory: dir, timeout: 2, isClosed: {
            checks += 1
            return checks > 1
        })) { error in
            XCTAssertTrue(error is LaunchClosed)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path))
        XCTAssertEqual(checks, 2)
    }
}

final class SDKTests: XCTestCase {
    func testReadAndWriteRoundTrip() throws {
        let server = try FakeSDK(version: 5, device: { active in sample(active: active) })
        let client = try SDKClient.connect(port: server.port, name: "LED Switch", timeout: 2)
        defer { client.close(); server.stop() }
        XCTAssertEqual(client.protocolVersion, 4)
        var saved = SavedState()
        let off = try client.apply(saved: &saved, power: .off) { _, _ in true }
        XCTAssertEqual(off.map(\.outcome), ["done", "done"])
        XCTAssertEqual(off.map(\.reason), ["off-mode", "off-mode"])
        let on = try client.apply(saved: &saved, power: .on, updatePower: false) { _, _ in true }
        XCTAssertEqual(on.map(\.reason), ["original", "no-on-mode"])
        let ids = server.packetIDs
        XCTAssertTrue(ids.contains(40))
        XCTAssertTrue(ids.contains(1101))
        let again = try client.apply(saved: &saved, power: .off) { key, _ in key.contains("Other") }
        XCTAssertEqual(again.map(\.outcome), ["done"])
        XCTAssertEqual(server.modeWrites, 4)
    }

    func testEmptyDeviceList() throws {
        let server = try FakeSDK(version: 4, device: nil)
        let client = try SDKClient.connect(port: server.port, name: "LED Switch", timeout: 2)
        defer { client.close(); server.stop() }
        XCTAssertEqual(try client.devices().count, 0)
        XCTAssertEqual(banner(deviceCount: 0, phase: .ready), .empty)
    }

    func testDirectLedWrite() throws {
        let server = try FakeSDK(version: 4, device: { _ in directDevice() })
        let client = try SDKClient.connect(port: server.port, name: "LED Switch", timeout: 2)
        defer { client.close(); server.stop() }
        _ = try client.devices()
        let mode = Mode(index: 0, name: "Direct", colorMode: .perLed, colors: [])
        try client.updateMode(device: 0, mode: mode)
        try client.updateLeds(device: 0, colors: [.black])
        let deadline = Date().addingTimeInterval(1)
        while Date() < deadline && server.packetIDs.filter({ $0 == 1050 }).isEmpty { Thread.sleep(forTimeInterval: 0.01) }
        XCTAssertEqual(server.packetIDs.filter { $0 == 1050 }.count, 1)
        XCTAssertEqual(server.packetIDs.filter { $0 == 1101 }.count, 1)
    }
}

private func sample(active: Int) -> [Data] {
    [
        controller(name: "DeathAdder", location: "1532:0098", active: active, modes: [
            mode(name: "Off", colorMode: 0, colors: []),
            mode(name: "Static", colorMode: 2, colors: [RGB(9, 8, 7)]),
        ], leds: []),
        controller(name: "Other", location: "other", active: 0, modes: [mode(name: "Off", colorMode: 0, colors: [])], leds: []),
    ]
}

private func directDevice() -> [Data] {
    [controller(name: "Strip", location: "strip", active: 0, modes: [
        mode(name: "Direct", colorMode: 1, colors: []),
    ], leds: [RGB.white])]
}

private func mode(name: String, colorMode: UInt32, colors: [RGB]) -> Data {
    var data = str(name)
    data.append(i32(0))
    data.append(u32(0))
    data.append(u32(0)); data.append(u32(0))
    data.append(u32(0)); data.append(u32(100))
    data.append(u32(UInt32(colors.count))); data.append(u32(max(1, UInt32(colors.count))))
    data.append(u32(0)); data.append(u32(50)); data.append(u32(0)); data.append(u32(colorMode))
    data.append(colorList(colors))
    return data
}

private func controller(name: String, location: String, active: Int, modes: [Data], leds: [RGB]) -> Data {
    var body = Data()
    body.append(i32(6))
    body.append(str(name)); body.append(str("Razer")); body.append(str("")); body.append(str("")); body.append(str("")); body.append(str(location))
    body.append(u16(UInt16(modes.count)))
    body.append(i32(Int32(active)))
    for mode in modes { body.append(mode) }
    body.append(u16(0))
    body.append(u16(UInt16(leds.count)))
    for _ in leds { body.append(str("LED")); body.append(u32(0)) }
    body.append(colorList(leds))
    var packet = u32(UInt32(body.count + 4))
    packet.append(body)
    return packet
}

private func str(_ value: String) -> Data {
    var raw = Data(value.utf8)
    raw.append(0)
    return u16(UInt16(raw.count)) + raw
}

private func colorList(_ colors: [RGB]) -> Data {
    var data = u16(UInt16(colors.count))
    for color in colors { data.append(contentsOf: [color.r, color.g, color.b, 0]) }
    return data
}

private func u16(_ value: UInt16) -> Data { Data([UInt8(value & 0xff), UInt8(value >> 8)]) }
private func u32(_ value: UInt32) -> Data { u16(UInt16(value & 0xffff)) + u16(UInt16(value >> 16)) }
private func i32(_ value: Int32) -> Data { u32(UInt32(bitPattern: value)) }

final class FakeSDK {
    let port: Int
    private let fd: Int32
    private var thread: Thread?
    private let lock = NSLock()
    private var packets: [(UInt32, Data)] = []
    private var active = 1
    private let device: ((Int) -> [Data])?
    var packetIDs: [UInt32] { lock.lock(); defer { lock.unlock() }; return packets.map(\.0) }
    var modeWrites: Int { packetIDs.filter { $0 == 1101 }.count }

    init(version: UInt32, device: ((Int) -> [Data])?) throws {
        self.device = device
        let sock = socket(AF_INET, SOCK_STREAM, 0)
        fd = sock
        if sock < 0 { throw SDKError.closed }
        var one: Int32 = 1
        setsockopt(sock, SOL_SOCKET, SO_REUSEADDR, &one, socklen_t(MemoryLayout<Int32>.size))
        var addr = sockaddr_in()
        addr.sin_family = sa_family_t(AF_INET)
        addr.sin_port = 0
        addr.sin_addr.s_addr = inet_addr("127.0.0.1")
        let bound = withUnsafePointer(to: &addr) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.bind(sock, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
        }
        if bound != 0 || Darwin.listen(sock, 1) != 0 { Darwin.close(sock); throw SDKError.closed }
        var named = sockaddr_in()
        var length = socklen_t(MemoryLayout<sockaddr_in>.size)
        _ = withUnsafeMutablePointer(to: &named) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.getsockname(sock, $0, &length) }
        }
        port = Int(UInt16(bigEndian: named.sin_port))
        thread = Thread { [weak self] in self?.serve(version: version) }
        thread?.start()
    }

    func stop() { Darwin.shutdown(fd, SHUT_RDWR); Darwin.close(fd); thread?.cancel() }

    private func serve(version: UInt32) {
        let client = accept(fd, nil, nil)
        if client < 0 { return }
        defer { Darwin.close(client) }
        while true {
            guard let header = readExact(client, 16) else { return }
            if String(data: header.prefix(4), encoding: .ascii) != "ORGB" { return }
            let deviceIndex = u32(header, 4)
            let id = u32(header, 8)
            let size = Int(u32(header, 12))
            guard let payload = readExact(client, size) else { return }
            lock.lock(); packets.append((id, payload)); lock.unlock()
            if id == 40 { reply(client, deviceIndex, id, u32data(version)) }
            if id == 0 {
                let count = UInt32(self.device?(active).count ?? 0)
                reply(client, deviceIndex, id, u32data(count))
            }
            if id == 1, let blob = self.device?(active)[Int(deviceIndex)] { reply(client, deviceIndex, id, blob) }
            if id == 1101, payload.count >= 8 { active = Int(int32(payload, 4)) }
        }
    }

    private func reply(_ fd: Int32, _ device: UInt32, _ id: UInt32, _ data: Data) {
        var packet = Data("ORGB".utf8)
        packet.append(u32data(device)); packet.append(u32data(id)); packet.append(u32data(UInt32(data.count))); packet.append(data)
        packet.withUnsafeBytes { raw in _ = Darwin.write(fd, raw.baseAddress, raw.count) }
    }
}

private func readExact(_ fd: Int32, _ count: Int) -> Data? {
    if count == 0 { return Data() }
    var out = Data(count: count)
    var got = 0
    while got < count {
        let n = out.withUnsafeMutableBytes { Darwin.read(fd, $0.baseAddress!.advanced(by: got), count - got) }
        if n <= 0 { return nil }
        got += n
    }
    return out
}

private func u32(_ data: Data, _ offset: Int) -> UInt32 {
    let b = [UInt8](data)
    return UInt32(b[offset]) | UInt32(b[offset + 1]) << 8 | UInt32(b[offset + 2]) << 16 | UInt32(b[offset + 3]) << 24
}

private func int32(_ data: Data, _ offset: Int) -> Int32 { Int32(bitPattern: u32(data, offset)) }
private func u32data(_ value: UInt32) -> Data { u32(value) }

private func freePort() -> Int { (try? boundPort(closeAfter: true)) ?? 39821 }

private func boundPort(closeAfter: Bool = false) throws -> Int {
    let fd = socket(AF_INET, SOCK_STREAM, 0)
    var one: Int32 = 1
    setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &one, socklen_t(MemoryLayout<Int32>.size))
    var addr = sockaddr_in()
    addr.sin_family = sa_family_t(AF_INET)
    addr.sin_port = 0
    addr.sin_addr.s_addr = inet_addr("127.0.0.1")
    let bound = withUnsafePointer(to: &addr) { pointer in
        pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { bind(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
    }
    if bound != 0 { Darwin.close(fd); throw SDKError.closed }
    var named = sockaddr_in()
    var length = socklen_t(MemoryLayout<sockaddr_in>.size)
    _ = withUnsafeMutablePointer(to: &named) { pointer in
        pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { listen(fd, 1); return getsockname(fd, $0, &length) }
    }
    let port = Int(UInt16(bigEndian: named.sin_port))
    if closeAfter { Darwin.close(fd) }
    return port
}

private func listenerScript(dir: URL, failPort: Int?) throws -> URL {
    let script = dir.appendingPathComponent("listen.sh")
    let fail = failPort.map(String.init) ?? ""
    let body = """
    #!/bin/sh
    port=""
    prev=""
    for arg in "$@"; do
      if [ "$prev" = "--server-port" ]; then
        port=$arg
      fi
      prev=$arg
    done
    if [ -n "\(fail)" ] && [ "$port" = "\(fail)" ]; then
      exit 1
    fi
    exec /usr/bin/python3 -c 'import socket,sys,time
    s=socket.socket()
    s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    s.bind(("127.0.0.1", int(sys.argv[1])))
    s.listen(8)
    time.sleep(30)' "$port"
    """
    try body.write(to: script, atomically: true, encoding: .utf8)
    try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
    return script
}

private final class HeldPort {
    let fd: Int32
    let port: Int
    init() throws {
        let sock = socket(AF_INET, SOCK_STREAM, 0)
        fd = sock
        if sock < 0 { throw SDKError.closed }
        var one: Int32 = 1
        setsockopt(sock, SOL_SOCKET, SO_REUSEADDR, &one, socklen_t(MemoryLayout<Int32>.size))
        var addr = sockaddr_in()
        addr.sin_family = sa_family_t(AF_INET)
        addr.sin_port = 0
        addr.sin_addr.s_addr = inet_addr("127.0.0.1")
        let bound = withUnsafePointer(to: &addr) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.bind(sock, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
        }
        if bound != 0 || Darwin.listen(sock, 1) != 0 {
            Darwin.close(sock)
            throw SDKError.closed
        }
        var named = sockaddr_in()
        var length = socklen_t(MemoryLayout<sockaddr_in>.size)
        _ = withUnsafeMutablePointer(to: &named) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.getsockname(sock, $0, &length) }
        }
        port = Int(UInt16(bigEndian: named.sin_port))
    }
    func close() { Darwin.close(fd) }
}

private func temp() -> URL {
    let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString, isDirectory: true)
    try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
    return url
}
