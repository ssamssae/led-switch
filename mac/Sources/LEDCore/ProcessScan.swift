import Darwin
import Foundation

@_silgen_name("proc_listallpids")
private func proc_listallpids(_ buffer: UnsafeMutableRawPointer?, _ buffersize: Int32) -> Int32

@_silgen_name("proc_pidpath")
private func proc_pidpath(_ pid: Int32, _ buffer: UnsafeMutableRawPointer?, _ buffersize: UInt32) -> Int32

@_silgen_name("proc_pidinfo")
private func proc_pidinfo(_ pid: Int32, _ flavor: Int32, _ arg: UInt64, _ buffer: UnsafeMutableRawPointer?, _ buffersize: Int32) -> Int32

public struct ProcessSnap: Equatable, Sendable {
    public var pid: Int32
    public var ppid: Int32
    public var path: String
    public init(pid: Int32, ppid: Int32, path: String) {
        self.pid = pid
        self.ppid = ppid
        self.path = path
    }
}

public func executablePath(_ pid: Int32) -> String? {
    var buffer = [UInt8](repeating: 0, count: 4096)
    let got = buffer.withUnsafeMutableBytes { raw -> Int32 in
        guard let base = raw.baseAddress else { return 0 }
        return proc_pidpath(pid, base, UInt32(raw.count))
    }
    if got <= 0 { return nil }
    return buffer.withUnsafeBytes { raw -> String? in
        guard let base = raw.baseAddress?.assumingMemoryBound(to: CChar.self) else { return nil }
        return String(cString: base)
    }
}

public func parentPid(_ pid: Int32) -> Int32? {
    var buffer = [UInt8](repeating: 0, count: 136)
    let got = buffer.withUnsafeMutableBytes { raw -> Int32 in
        proc_pidinfo(pid, 3, 0, raw.baseAddress, Int32(raw.count))
    }
    if got < 20 { return nil }
    let value = buffer.withUnsafeBytes { $0.load(fromByteOffset: 16, as: UInt32.self) }
    return Int32(bitPattern: value)
}

public func executablePaths() -> [String] {
    let guess = proc_listallpids(nil, 0)
    if guess <= 0 { return [] }
    var pids = [Int32](repeating: 0, count: Int(guess) + 32)
    let bytes = pids.withUnsafeMutableBytes { raw in
        proc_listallpids(raw.baseAddress, Int32(raw.count))
    }
    if bytes <= 0 { return [] }
    let count = min(pids.count, Int(bytes) / MemoryLayout<Int32>.size)
    var paths: [String] = []
    for pid in pids.prefix(count) where pid > 0 {
        if let path = executablePath(pid) { paths.append(path) }
    }
    return paths
}

func canonicalPath(_ path: String) -> String {
    URL(fileURLWithPath: path).resolvingSymlinksInPath().path.precomposedStringWithCanonicalMapping
}

public func isForeignOpenRGB(executablePath: String, ownBundlePath: String) -> Bool {
    let exe = canonicalPath(executablePath)
    guard URL(fileURLWithPath: exe).lastPathComponent == "OpenRGB" else { return false }
    let bundle = canonicalPath(ownBundlePath)
    if bundle.isEmpty || bundle == "/" { return true }
    let prefix = bundle.hasSuffix("/") ? bundle : bundle + "/"
    return !exe.hasPrefix(prefix)
}

public func foreignOpenRGBRunning(paths: [String], ownBundlePath: String) -> Bool {
    paths.contains { isForeignOpenRGB(executablePath: $0, ownBundlePath: ownBundlePath) }
}

public func foreignOpenRGBRunning(ownBundlePath: String) -> Bool {
    foreignOpenRGBRunning(paths: executablePaths(), ownBundlePath: ownBundlePath)
}

public func shouldReapOrphan(owner: ProcessSnap, bundlePath: String) -> Bool {
    guard owner.ppid == 1 else { return false }
    let bundle = canonicalPath(bundlePath)
    guard !bundle.isEmpty, bundle != "/" else { return false }
    let path = canonicalPath(owner.path)
    let prefix = bundle.hasSuffix("/") ? bundle : bundle + "/"
    guard path.hasPrefix(prefix) else { return false }
    return URL(fileURLWithPath: path).lastPathComponent == "OpenRGB"
}

public func listener(on port: Int) -> ProcessSnap? {
    let process = Process()
    process.executableURL = URL(fileURLWithPath: "/usr/sbin/lsof")
    process.arguments = ["-nP", "-iTCP:\(port)", "-sTCP:LISTEN", "-t"]
    let pipe = Pipe()
    process.standardOutput = pipe
    process.standardError = FileHandle.nullDevice
    guard (try? process.run()) != nil else { return nil }
    process.waitUntilExit()
    let text = String(data: pipe.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
    guard let pid = text.split(whereSeparator: \.isWhitespace).compactMap({ Int32($0) }).first else { return nil }
    guard let path = executablePath(pid), let ppid = parentPid(pid) else { return nil }
    return ProcessSnap(pid: pid, ppid: ppid, path: path)
}

public func reapOrphanListener(port: Int, bundlePath: String) {
    guard let owner = listener(on: port), shouldReapOrphan(owner: owner, bundlePath: bundlePath) else { return }
    kill(owner.pid, SIGTERM)
    let deadline = Date().addingTimeInterval(2)
    while Date() < deadline && portOpen(port, timeout: 0.05) && processAlive(owner.pid) {
        Thread.sleep(forTimeInterval: 0.05)
    }
    if portOpen(port, timeout: 0.05) && processAlive(owner.pid) {
        kill(owner.pid, SIGKILL)
    }
    let gone = Date().addingTimeInterval(1)
    while Date() < gone && portOpen(port, timeout: 0.05) {
        Thread.sleep(forTimeInterval: 0.05)
    }
}

private func processAlive(_ pid: Int32) -> Bool {
    if kill(pid, 0) == 0 { return true }
    return errno != ESRCH
}
