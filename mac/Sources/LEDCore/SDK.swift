import Darwin
import Foundation

public enum SDKError: Error, Equatable {
    case badHost, timeout, closed, badMagic, truncated, tooLarge, tooMany, badString, noMatch
}

public final class SDKClient {
    static let maxVersion: UInt32 = 4
    private static let maxPacket = 16 * 1024 * 1024
    private let fd: Int32
    private let lock = NSLock()
    private var open = true
    public private(set) var protocolVersion: UInt32 = 0
    public private(set) var listChanged = false

    private init(fd: Int32) { self.fd = fd }

    public static func connect(host: String = "127.0.0.1", port: Int, name: String, timeout: TimeInterval) throws -> SDKClient {
        if host != "127.0.0.1" { throw SDKError.badHost }
        let fd = socket(AF_INET, SOCK_STREAM, 0)
        if fd < 0 { throw SDKError.closed }
        var one: Int32 = 1
        setsockopt(fd, IPPROTO_TCP, TCP_NODELAY, &one, socklen_t(MemoryLayout<Int32>.size))
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &one, socklen_t(MemoryLayout<Int32>.size))
        var flags = fcntl(fd, F_GETFL)
        _ = fcntl(fd, F_SETFL, flags | O_NONBLOCK)
        var addr = sockaddr_in()
        addr.sin_family = sa_family_t(AF_INET)
        addr.sin_port = in_port_t(UInt16(port)).bigEndian
        addr.sin_addr.s_addr = inet_addr("127.0.0.1")
        let started = withUnsafePointer(to: &addr) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { Darwin.connect(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
        }
        if started < 0 && errno != EINPROGRESS {
            Darwin.close(fd); throw SDKError.closed
        }
        var pollfd = pollfd(fd: fd, events: Int16(POLLOUT), revents: 0)
        let waited = poll(&pollfd, 1, Int32(max(1, timeout * 1000)))
        var soerr: Int32 = 0
        var solen = socklen_t(MemoryLayout<Int32>.size)
        getsockopt(fd, SOL_SOCKET, SO_ERROR, &soerr, &solen)
        if waited <= 0 || soerr != 0 { Darwin.close(fd); throw waited == 0 ? SDKError.timeout : SDKError.closed }
        _ = fcntl(fd, F_SETFL, flags)
        var tv = timeval(tv_sec: Int(timeout), tv_usec: Int32((timeout - floor(timeout)) * 1_000_000))
        setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &tv, socklen_t(MemoryLayout<timeval>.size))
        let client = SDKClient(fd: fd)
        do {
            try client.send(device: 0, id: 40, payload: le(Self.maxVersion))
            let version = try readU32(client.response(device: 0, id: 40))
            client.protocolVersion = min(version, Self.maxVersion)
            var named = Data(name.utf8)
            named.append(0)
            try client.send(device: 0, id: 50, payload: named)
            return client
        } catch {
            client.close()
            throw error
        }
    }

    public func devices() throws -> [Device] {
        try locked {
            listChanged = false
            try send(device: 0, id: 0, payload: Data())
            let count = try readU32(response(device: 0, id: 0))
            if count > 4096 { throw SDKError.tooMany }
            var found: [Device] = []
            for index in 0..<count {
                try send(device: index, id: 1, payload: le(protocolVersion))
                found.append(try parseDevice(index: Int(index), payload: response(device: index, id: 1), version: protocolVersion))
            }
            return found
        }
    }

    public func updateMode(device: Int, mode: Mode) throws {
        if device < 0 || mode.index < 0 { throw SDKError.badString }
        try locked {
            var body = Data()
            body.append(le(UInt32(0)))
            body.append(le(Int32(mode.index)))
            body.append(text(mode.name))
            body.append(le(mode.value))
            body.append(le(mode.flags.rawValue))
            body.append(le(mode.speedMin)); body.append(le(mode.speedMax))
            if protocolVersion >= 3 { body.append(le(mode.brightnessMin)); body.append(le(mode.brightnessMax)) }
            body.append(le(mode.colorsMin)); body.append(le(mode.colorsMax)); body.append(le(mode.speed))
            if protocolVersion >= 3 { body.append(le(mode.brightness)) }
            body.append(le(mode.direction)); body.append(le(mode.colorMode.rawValue)); body.append(colors(mode.colors))
            body.replaceSubrange(0..<4, with: le(UInt32(body.count)))
            try send(device: UInt32(device), id: 1101, payload: body)
        }
    }

    public func updateLeds(device: Int, colors leds: [RGB]) throws {
        if device < 0 { throw SDKError.badString }
        try locked {
            var body = Data(le(UInt32(0)))
            body.append(colors(leds))
            body.replaceSubrange(0..<4, with: le(UInt32(body.count)))
            try send(device: UInt32(device), id: 1050, payload: body)
        }
    }

    public func close() {
        lock.lock(); open = false; lock.unlock()
        Darwin.close(fd)
    }

    private func locked<T>(_ body: () throws -> T) throws -> T {
        lock.lock(); defer { lock.unlock() }
        if !open { throw SDKError.closed }
        return try body()
    }

    private func send(device: UInt32, id: UInt32, payload: Data) throws {
        var packet = Data("ORGB".utf8)
        packet.append(le(device)); packet.append(le(id)); packet.append(le(UInt32(payload.count))); packet.append(payload)
        try writeAll(packet)
    }

    private func response(device expectedDevice: UInt32, id expected: UInt32) throws -> Data {
        for _ in 0..<1024 {
            let magic = try readExact(4)
            if String(data: magic, encoding: .ascii) != "ORGB" { throw SDKError.badMagic }
            let device = try readU32(readExact(4))
            let id = try readU32(readExact(4))
            let count = try readU32(readExact(4))
            if count > Self.maxPacket { throw SDKError.tooLarge }
            let payload = try readExact(Int(count))
            if id == 100 { listChanged = true }
            if id == expected && device == expectedDevice { return payload }
        }
        throw SDKError.noMatch
    }

    private func readExact(_ count: Int) throws -> Data {
        var out = Data(count: count)
        var got = 0
        while got < count {
            let n = out.withUnsafeMutableBytes { raw -> Int in
                guard let base = raw.baseAddress else { return -1 }
                return Darwin.read(fd, base.advanced(by: got), count - got)
            }
            if n == 0 { throw SDKError.closed }
            if n < 0 {
                if errno == EINTR { continue }
                if errno == EAGAIN || errno == EWOULDBLOCK { throw SDKError.timeout }
                throw SDKError.closed
            }
            got += n
        }
        return out
    }

    private func writeAll(_ data: Data) throws {
        var failed = false
        data.withUnsafeBytes { raw in
            var sent = 0
            while sent < raw.count {
                let n = Darwin.write(fd, raw.baseAddress!.advanced(by: sent), raw.count - sent)
                if n < 0 {
                    if errno == EINTR { continue }
                    failed = true
                    return
                }
                sent += n
            }
        }
        if failed { throw SDKError.closed }
    }
}

func parseDevice(index: Int, payload: Data, version: UInt32) throws -> Device {
    var reader = Reader(payload)
    let size = try reader.u32()
    if size != UInt32(payload.count) { throw SDKError.truncated }
    let kind = Int(try reader.i32())
    let name = try reader.text()
    let vendor = version >= 1 ? try reader.text() : ""
    let detail = try reader.text()
    _ = try reader.text()
    let serial = try reader.text()
    let location = try reader.text()
    let modeCount = Int(try reader.u16())
    let active = Int(try reader.i32())
    var modes: [Mode] = []
    for i in 0..<modeCount { modes.append(try reader.mode(i, version: version)) }
    let zones = Int(try reader.u16())
    for _ in 0..<zones {
        _ = try reader.text()
        _ = try reader.u32(); _ = try reader.u32(); _ = try reader.u32(); _ = try reader.u32()
        _ = try reader.bytes(Int(try reader.u16()))
        if version >= 4 {
            let segments = Int(try reader.u16())
            for _ in 0..<segments {
                _ = try reader.text()
                _ = try reader.u32(); _ = try reader.u32(); _ = try reader.u32()
            }
        }
    }
    let leds = Int(try reader.u16())
    for _ in 0..<leds { _ = try reader.text(); _ = try reader.u32() }
    let colors = try reader.colors()
    if reader.left != 0 { throw SDKError.truncated }
    return Device(index: index, name: name, vendor: vendor, detail: detail, serial: serial, location: location,
                  kind: kind, active: active, modes: modes, leds: colors)
}

struct Reader {
    var data: Data
    var cursor = 0
    var left: Int { data.count - cursor }
    init(_ data: Data) { self.data = data }
    mutating func u8() throws -> UInt8 {
        guard cursor < data.count else { throw SDKError.truncated }
        defer { cursor += 1 }
        return data[cursor]
    }
    mutating func u16() throws -> UInt16 { UInt16(try u8()) | (UInt16(try u8()) << 8) }
    mutating func u32() throws -> UInt32 { UInt32(try u16()) | (UInt32(try u16()) << 16) }
    mutating func i32() throws -> Int32 { Int32(bitPattern: try u32()) }
    mutating func bytes(_ n: Int) throws -> Data {
        guard n >= 0, cursor + n <= data.count else { throw SDKError.truncated }
        defer { cursor += n }
        return data.subdata(in: cursor..<(cursor + n))
    }
    mutating func text() throws -> String {
        let n = Int(try u16())
        if n == 0 { throw SDKError.badString }
        let raw = try bytes(n)
        if raw.last != 0 { throw SDKError.badString }
        guard let text = String(data: raw.dropLast(), encoding: .utf8) else { throw SDKError.badString }
        return text
    }
    mutating func colors() throws -> [RGB] {
        let n = Int(try u16())
        var out: [RGB] = []
        for _ in 0..<n { out.append(RGB(try u8(), try u8(), try u8())); _ = try u8() }
        return out
    }
    mutating func mode(_ index: Int, version: UInt32) throws -> Mode {
        let name = try text()
        let value = try i32()
        let flags = ModeFlags(rawValue: try u32())
        let speedMin = try u32(), speedMax = try u32()
        let brightnessMin = version >= 3 ? try u32() : 0
        let brightnessMax = version >= 3 ? try u32() : 0
        let colorsMin = try u32(), colorsMax = try u32(), speed = try u32()
        let brightness = version >= 3 ? try u32() : 0
        let direction = try u32()
        let colorMode = ColorMode(rawValue: try u32()) ?? .none
        return Mode(index: index, name: name, value: value, flags: flags, speedMin: speedMin, speedMax: speedMax,
                    brightnessMin: brightnessMin, brightnessMax: brightnessMax, colorsMin: colorsMin, colorsMax: colorsMax,
                    speed: speed, brightness: brightness, direction: direction, colorMode: colorMode, colors: try colors())
    }
}

func le<T: FixedWidthInteger>(_ value: T) -> Data {
    var little = value.littleEndian
    return Data(bytes: &little, count: MemoryLayout<T>.size)
}

private func readU32(_ data: Data) throws -> UInt32 {
    var reader = Reader(data)
    let value = try reader.u32()
    if reader.left != 0 { throw SDKError.truncated }
    return value
}

private func text(_ value: String) -> Data {
    var raw = Data(value.utf8)
    raw.append(0)
    return le(UInt16(raw.count)) + raw
}

private func colors(_ values: [RGB]) -> Data {
    var data = le(UInt16(values.count))
    for color in values { data.append(color.r); data.append(color.g); data.append(color.b); data.append(0) }
    return data
}
