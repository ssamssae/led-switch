import Darwin
import Foundation

public enum ServerError: Error, Equatable {
    case missingBinary, portInUse, serverExited, timeout
}

public let ownListenerPorts = [26742, 26743, 26744]

public struct LaunchClosed: Error, Equatable {}

/// `serverExited` 또는 `portInUse` 이면 다음 포트를 한 번 더 시도한다.
/// 이미 닫힌 뒤에는 다음 포트를 시도하지 않는다.
public func launchAcrossPorts(executable: URL, ports: [Int], configDirectory: URL, timeout: TimeInterval, isClosed: () -> Bool, onStart: ((OwnedServer) -> Void)? = nil) throws -> OwnedServer {
    var last: Error = ServerError.serverExited
    for port in ports {
        if isClosed() { throw LaunchClosed() }
        do {
            return try OwnedServer.launch(executable: executable, port: port, configDirectory: configDirectory, timeout: timeout, onStart: onStart)
        } catch let error as ServerError where error == .portInUse || error == .serverExited {
            last = error
        }
    }
    throw last
}

public final class OwnedServer {
    public let port: Int
    public let ownsProcess: Bool
    private let lock = NSLock()
    private var process: Process?
    private var wrote = false

    public init(port: Int, ownsProcess: Bool, process: Process?) {
        self.port = port
        self.ownsProcess = ownsProcess
        self.process = process
    }

    public var processIdentifier: Int32 {
        lock.lock(); defer { lock.unlock() }
        return process?.processIdentifier ?? -1
    }

    public static func launch(executable: URL, port: Int, configDirectory: URL, timeout: TimeInterval, onStart: ((OwnedServer) -> Void)? = nil) throws -> OwnedServer {
        if !FileManager.default.isExecutableFile(atPath: executable.path) { throw ServerError.missingBinary }
        if portOpen(port, timeout: 0.2) { throw ServerError.portInUse }
        try FileManager.default.createDirectory(at: configDirectory, withIntermediateDirectories: true)
        let process = Process()
        process.executableURL = executable
        process.arguments = ["--server", "--server-host", "127.0.0.1", "--server-port", String(port), "--noautoconnect", "--config", configDirectory.path]
        process.currentDirectoryURL = executable.deletingLastPathComponent()
        let log = FileHandle.nullDevice
        process.standardOutput = log
        process.standardError = log
        do { try process.run() } catch { throw ServerError.serverExited }
        let owned = OwnedServer(port: port, ownsProcess: true, process: process)
        onStart?(owned)
        let deadline = Date().addingTimeInterval(timeout)
        while Date() < deadline {
            if !process.isRunning {
                process.waitUntilExit()
                throw ServerError.serverExited
            }
            if portOpen(port, timeout: 0.2) { return owned }
            Thread.sleep(forTimeInterval: 0.1)
        }
        owned.stop()
        throw ServerError.timeout
    }

    public func markWrote() { wrote = true }

    public func stop() {
        lock.lock()
        let process = self.process
        let shouldWait = wrote
        self.process = nil
        lock.unlock()
        guard ownsProcess, let process else { return }
        if shouldWait { Thread.sleep(forTimeInterval: 3) }
        let pid = process.processIdentifier
        if process.isRunning {
            process.terminate()
            let deadline = Date().addingTimeInterval(3)
            while process.isRunning && Date() < deadline { Thread.sleep(forTimeInterval: 0.1) }
            if process.isRunning { kill(pid, SIGKILL) }
        }
        for child in childPids(pid) { kill(child, SIGTERM) }
    }
}

public func portOpen(_ port: Int, timeout: TimeInterval) -> Bool {
    let fd = socket(AF_INET, SOCK_STREAM, 0)
    if fd < 0 { return false }
    defer { Darwin.close(fd) }
    var flags = fcntl(fd, F_GETFL)
    _ = fcntl(fd, F_SETFL, flags | O_NONBLOCK)
    var addr = sockaddr_in()
    addr.sin_family = sa_family_t(AF_INET)
    addr.sin_port = in_port_t(UInt16(port)).bigEndian
    addr.sin_addr.s_addr = inet_addr("127.0.0.1")
    let started = withUnsafePointer(to: &addr) { pointer in
        pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.connect(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
    }
    if started == 0 { return true }
    if errno != EINPROGRESS { return false }
    var waited = pollfd(fd: fd, events: Int16(POLLOUT), revents: 0)
    if poll(&waited, 1, Int32(max(1, timeout * 1000))) <= 0 { return false }
    var soerr: Int32 = 0
    var solen = socklen_t(MemoryLayout<Int32>.size)
    getsockopt(fd, SOL_SOCKET, SO_ERROR, &soerr, &solen)
    return soerr == 0
}

private func childPids(_ parent: Int32) -> [Int32] {
    let process = Process()
    process.executableURL = URL(fileURLWithPath: "/usr/bin/pgrep")
    process.arguments = ["-P", String(parent)]
    let pipe = Pipe()
    process.standardOutput = pipe
    process.standardError = FileHandle.nullDevice
    guard (try? process.run()) != nil else { return [] }
    process.waitUntilExit()
    let data = pipe.fileHandleForReading.readDataToEndOfFile()
    return String(data: data, encoding: .utf8)?.split(separator: "\n").compactMap { Int32($0) } ?? []
}
