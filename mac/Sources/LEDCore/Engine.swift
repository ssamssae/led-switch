import Foundation

public struct RGB: Equatable, Codable, Sendable {
    public var r, g, b: UInt8
    public init(_ r: UInt8, _ g: UInt8, _ b: UInt8) { self.r = r; self.g = g; self.b = b }
    public static let black = RGB(0, 0, 0)
    public static let white = RGB(255, 255, 255)
}

public struct ModeFlags: OptionSet, Equatable, Sendable {
    public var rawValue: UInt32
    public init(rawValue: UInt32) { self.rawValue = rawValue }
    public static let speed = ModeFlags(rawValue: 1)
    public static let brightness = ModeFlags(rawValue: 16)
    public static let automaticSave = ModeFlags(rawValue: 512)
}

public enum ColorMode: UInt32, Equatable, Sendable {
    case none = 0, perLed = 1, modeSpecific = 2, random = 3
}

public struct Mode: Equatable, Sendable {
    public var index: Int
    public var name: String
    public var value: Int32
    public var flags: ModeFlags
    public var speedMin, speedMax, brightnessMin, brightnessMax: UInt32
    public var colorsMin, colorsMax, speed, brightness, direction: UInt32
    public var colorMode: ColorMode
    public var colors: [RGB]
    public init(index: Int, name: String, value: Int32 = 0, flags: ModeFlags = [],
                speedMin: UInt32 = 0, speedMax: UInt32 = 0, brightnessMin: UInt32 = 0, brightnessMax: UInt32 = 0,
                colorsMin: UInt32 = 0, colorsMax: UInt32 = 0, speed: UInt32 = 0, brightness: UInt32 = 0,
                direction: UInt32 = 0, colorMode: ColorMode = .none, colors: [RGB] = []) {
        self.index = index; self.name = name; self.value = value; self.flags = flags
        self.speedMin = speedMin; self.speedMax = speedMax
        self.brightnessMin = brightnessMin; self.brightnessMax = brightnessMax
        self.colorsMin = colorsMin; self.colorsMax = colorsMax
        self.speed = speed; self.brightness = brightness; self.direction = direction
        self.colorMode = colorMode; self.colors = colors
    }
}

public struct Device: Equatable, Sendable {
    public var index: Int
    public var name, vendor, detail, serial, location: String
    public var kind: Int
    public var active: Int
    public var modes: [Mode]
    public var leds: [RGB]
    public init(index: Int, name: String, vendor: String = "", detail: String = "", serial: String = "", location: String = "",
                kind: Int = 6, active: Int = 0, modes: [Mode] = [], leds: [RGB] = []) {
        self.index = index; self.name = name; self.vendor = vendor; self.detail = detail; self.serial = serial
        self.location = location; self.kind = kind; self.active = active; self.modes = modes; self.leds = leds
    }
    public func mode(named name: String) -> Mode? {
        modes.first { $0.name.compare(name, options: .caseInsensitive) == .orderedSame }
    }
    public var activeMode: Mode? { modes.first { $0.index == active } }
}

public struct Original: Equatable, Codable, Sendable {
    public var modeName: String
    public var modeColors: [RGB]
    public var ledColors: [RGB]
    public var speed, brightness, direction: UInt32
    public var trusted: Bool
    public init(modeName: String, modeColors: [RGB], ledColors: [RGB], speed: UInt32, brightness: UInt32, direction: UInt32, trusted: Bool) {
        self.modeName = modeName; self.modeColors = modeColors; self.ledColors = ledColors
        self.speed = speed; self.brightness = brightness; self.direction = direction; self.trusted = trusted
    }
}

public enum Power: String, Codable, Sendable { case on, off }

public struct SavedState: Equatable, Codable, Sendable {
    public var power: Power
    public var loginOff: Bool
    public var excluded: [String]
    public var originals: [String: Original]
    public var applied: [String: Power]
    public init(power: Power = .on, loginOff: Bool = false, excluded: [String] = [], originals: [String: Original] = [:], applied: [String: Power] = [:]) {
        self.power = power; self.loginOff = loginOff; self.excluded = excluded; self.originals = originals; self.applied = applied
    }
    public static func load(_ url: URL) -> SavedState {
        guard let data = try? Data(contentsOf: url), let state = try? JSONDecoder().decode(SavedState.self, from: data) else { return SavedState() }
        return state
    }
    public func save(_ url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONEncoder().encode(self).write(to: url, options: .atomic)
    }

    private enum CodingKeys: String, CodingKey { case power, loginOff, excluded, originals, applied }

    public init(from decoder: Decoder) throws {
        let box = try decoder.container(keyedBy: CodingKeys.self)
        power = try box.decodeIfPresent(Power.self, forKey: .power) ?? .on
        loginOff = try box.decodeIfPresent(Bool.self, forKey: .loginOff) ?? false
        excluded = try box.decodeIfPresent([String].self, forKey: .excluded) ?? []
        originals = try box.decodeIfPresent([String: Original].self, forKey: .originals) ?? [:]
        applied = try box.decodeIfPresent([String: Power].self, forKey: .applied) ?? [:]
    }

    public func encode(to encoder: Encoder) throws {
        var box = encoder.container(keyedBy: CodingKeys.self)
        try box.encode(power, forKey: .power)
        try box.encode(loginOff, forKey: .loginOff)
        try box.encode(excluded, forKey: .excluded)
        try box.encode(originals, forKey: .originals)
        try box.encode(applied, forKey: .applied)
    }
}

public enum Banner: Equatable, Sendable { case searching, empty, failed, foreign, ready }

public func banner(deviceCount: Int, phase: Banner) -> Banner {
    if phase == .ready { return deviceCount == 0 ? .empty : .ready }
    return phase
}

public enum StartupAction: Equatable, Sendable { case launch, adopt, refuse }

/// 사용자가 이미 켠 OpenRGB 가 있으면 우리 서버를 띄우지 않는다.
/// 포트만 열려 있어도 새로 띄우지 않는다.
public func startupAction(foreignRunning: Bool, foreignPortOpen: Bool) -> StartupAction {
    if foreignPortOpen { return .adopt }
    if foreignRunning { return .refuse }
    return .launch
}

func compactKeyPart(_ text: String) -> String {
    String(text.filter { !$0.isWhitespace })
}

/// 열쇠는 kind|name|serial 이다. 위치의 DevSrvsID 는 재부팅마다 바뀌므로 넣지 않는다.
/// 시리얼이 비어 있으면 #순번으로 구분한다.
public func assignKeys(_ devices: [Device]) -> [String] {
    var counts: [String: Int] = [:]
    return devices.map { device in
        let serial = compactKeyPart(device.serial)
        let base = "\(device.kind)|\(compactKeyPart(device.name))|\(serial)"
        if serial.isEmpty {
            let next = (counts[base] ?? 0) + 1
            counts[base] = next
            return base + "#\(next)"
        }
        let next = (counts[base] ?? 0) + 1
        counts[base] = next
        return next == 1 ? base : base + "#\(next)"
    }
}

public func deviceIsOn(_ device: Device) -> Bool {
    guard let mode = device.activeMode else { return false }
    if mode.name.compare("Off", options: .caseInsensitive) == .orderedSame { return false }
    let direct = mode.name.compare("Direct", options: .caseInsensitive) == .orderedSame
    let solid = mode.name.compare("Static", options: .caseInsensitive) == .orderedSame
    if direct || solid {
        let colors = mode.colorMode == .perLed ? device.leds : mode.colors
        if !colors.isEmpty && colors.allSatisfy({ $0 == .black }) { return false }
    }
    return true
}

public func directBlack(_ device: Device) -> Bool {
    guard let mode = device.activeMode else { return false }
    guard mode.name.compare("Direct", options: .caseInsensitive) == .orderedSame else { return false }
    let colors = mode.colorMode == .perLed ? device.leds : mode.colors
    return !colors.isEmpty && colors.allSatisfy { $0 == .black }
}

public enum LightDisplay: Equatable, Sendable { case on, off, unknown }

/// 이번 실행에서 쓴 값이 있으면 그것을, 없으면 저장한 마지막 성공 값을 보여 준다.
/// 둘 다 없고 Direct·검정이면 모름이다.
public func lightDisplay(device: Device, saved: Power?, appliedThisRun: Power?) -> LightDisplay {
    if let appliedThisRun { return appliedThisRun == .on ? .on : .off }
    if let saved { return saved == .on ? .on : .off }
    if directBlack(device) { return .unknown }
    return deviceIsOn(device) ? .on : .off
}

public func actionsEnabled(phase: Banner, busy: Bool) -> Bool {
    !busy && phase != .failed && phase != .foreign
}

public func problemNames(_ results: [DeviceResult]) -> [String] {
    results.filter { $0.outcome == "failed" || $0.outcome == "notPossible" }.map(\.name)
}

public func presentedPhase(requested: Banner, listFailed: Bool, deviceCount: Int) -> Banner {
    if listFailed { return .failed }
    if requested == .failed || requested == .foreign { return requested }
    return banner(deviceCount: deviceCount, phase: requested)
}

public func launchedAtLogin(event: NSAppleEventDescriptor?) -> Bool {
    guard let event, event.eventID == AEEventID(0x6F617070) else { return false }
    let lgit = OSType(0x6C676974)
    if event.paramDescriptor(forKeyword: AEKeyword(lgit)) != nil { return true }
    if let prop = event.paramDescriptor(forKeyword: AEKeyword(0x70726474)), prop.enumCodeValue == lgit { return true }
    return false
}

public enum ActionKind: Equatable, Sendable { case mode, impossible }

public struct DeviceAction: Equatable, Sendable {
    public var kind: ActionKind
    public var modeIndex: Int
    public var color: RGB?
    public var brightness: UInt32?
    public var speed: UInt32?
    public var direction: UInt32?
    public var restoreModeColors: [RGB]?
    public var restoreLeds: [RGB]?
    public var reason: String
}

public enum Planner {
    public static func off(_ device: Device) -> DeviceAction {
        if device.kind == 2, let direct = device.mode(named: "Direct"),
           device.name.range(of: #"\bMSI\b"#, options: .regularExpression) != nil,
           device.detail != "MSI GPU V2 Device" {
            return black(direct, device, "msi-gpu-v1-direct-black")
        }
        if let off = device.mode(named: "Off") {
            return DeviceAction(kind: .mode, modeIndex: off.index, color: nil, brightness: nil, speed: nil, direction: nil,
                                restoreModeColors: nil, restoreLeds: nil, reason: "off-mode")
        }
        if let direct = device.mode(named: "Direct") { return black(direct, device, "direct-black") }
        if let solid = device.mode(named: "Static") { return black(solid, device, "static-black") }
        return impossible("no-off-mode")
    }

    public static func on(_ device: Device, original: Original?) -> DeviceAction {
        if let original, original.trusted, let mode = device.mode(named: original.modeName) {
            return DeviceAction(kind: .mode, modeIndex: mode.index, color: nil, brightness: mode.flags.contains(.brightness) ? original.brightness : nil,
                                speed: original.speed, direction: original.direction, restoreModeColors: original.modeColors,
                                restoreLeds: original.ledColors, reason: "original")
        }
        for name in ["Rainbow Wave", "Rainbow", "Spectrum Cycle", "Color Cycle"] {
            if let mode = device.mode(named: name) {
                return DeviceAction(kind: .mode, modeIndex: mode.index, color: nil,
                                    brightness: mode.flags.contains(.brightness) ? brightness(mode, 100) : nil,
                                    speed: nil, direction: nil, restoreModeColors: nil, restoreLeds: nil, reason: "original-unknown-rainbow")
            }
        }
        return solid(device, .white, "original-unknown-white")
    }

    public static func capture(_ device: Device) -> Original {
        guard let mode = device.activeMode else {
            return Original(modeName: "", modeColors: [], ledColors: [], speed: 0, brightness: 0, direction: 0, trusted: false)
        }
        var trusted = mode.name.compare("Off", options: .caseInsensitive) != .orderedSame
            && !(mode.flags.contains(.brightness) && mode.brightness <= mode.brightnessMin)
        let colors = mode.colorMode == .perLed ? device.leds : mode.colorMode == .modeSpecific ? mode.colors : nil
        if let colors, colors.isEmpty || colors.allSatisfy({ $0 == .black }) { trusted = false }
        return Original(modeName: mode.name, modeColors: mode.colors, ledColors: device.leds,
                        speed: mode.speed, brightness: mode.brightness, direction: mode.direction, trusted: trusted)
    }

    private static func black(_ mode: Mode, _ device: Device, _ reason: String) -> DeviceAction {
        let leds = (mode.colorMode == .perLed || mode.name.compare("Direct", options: .caseInsensitive) == .orderedSame)
            ? Array(repeating: RGB.black, count: device.leds.count) : nil
        return DeviceAction(kind: .mode, modeIndex: mode.index, color: .black,
                            brightness: mode.flags.contains(.brightness) ? mode.brightnessMin : nil,
                            speed: nil, direction: nil, restoreModeColors: nil, restoreLeds: leds, reason: reason)
    }

    private static func solid(_ device: Device, _ color: RGB, _ reason: String) -> DeviceAction {
        if let mode = device.mode(named: "Static"), mode.colorMode == .modeSpecific || mode.colorMode == .perLed {
            return paint(mode, device, color, reason)
        }
        if let mode = device.mode(named: "Direct"), mode.colorMode == .perLed {
            return paint(mode, device, color, reason)
        }
        return impossible("no-on-mode")
    }

    private static func paint(_ mode: Mode, _ device: Device, _ color: RGB, _ reason: String) -> DeviceAction {
        let leds = mode.colorMode == .perLed ? Array(repeating: color, count: max(device.leds.count, 1)) : nil
        return DeviceAction(kind: .mode, modeIndex: mode.index, color: color,
                            brightness: mode.flags.contains(.brightness) ? brightness(mode, 100) : nil,
                            speed: nil, direction: nil, restoreModeColors: nil, restoreLeds: leds, reason: reason)
    }

    private static func brightness(_ mode: Mode, _ percent: Int) -> UInt32 {
        let span = max(Double(mode.brightnessMax) - Double(mode.brightnessMin), 0)
        return mode.brightnessMin + UInt32((span * Double(min(100, max(0, percent))) / 100).rounded())
    }

    private static func impossible(_ reason: String) -> DeviceAction {
        DeviceAction(kind: .impossible, modeIndex: -1, color: nil, brightness: nil, speed: nil, direction: nil,
                     restoreModeColors: nil, restoreLeds: nil, reason: reason)
    }
}

public struct DeviceResult: Equatable, Sendable {
    public var key, name, outcome, reason: String
    public init(key: String, name: String, outcome: String, reason: String) {
        self.key = key
        self.name = name
        self.outcome = outcome
        self.reason = reason
    }
}

public enum ApplyError: Error, Equatable { case disconnected }

extension SDKClient {
    public func apply(saved: inout SavedState, power: Power, updatePower: Bool = true, include: (String, Device) -> Bool) throws -> [DeviceResult] {
        let found = try devices()
        let keys = assignKeys(found)
        for (key, device) in zip(keys, found) {
            let known = saved.originals[key]
            if known?.trusted != true {
                let shot = Planner.capture(device)
                if shot.trusted || known == nil { saved.originals[key] = shot }
            }
        }
        var results: [DeviceResult] = []
        for (key, device) in zip(keys, found) where include(key, device) && !saved.excluded.contains(key) {
            let action = power == .off ? Planner.off(device) : Planner.on(device, original: saved.originals[key])
            if action.kind == .impossible {
                results.append(DeviceResult(key: key, name: device.name, outcome: "notPossible", reason: action.reason))
                continue
            }
            guard var mode = device.modes.first(where: { $0.index == action.modeIndex }) else {
                results.append(DeviceResult(key: key, name: device.name, outcome: "failed", reason: "verify-failed"))
                continue
            }
            if let colors = action.restoreModeColors { mode.colors = colors }
            if let color = action.color, mode.colorMode == .modeSpecific {
                mode.colors = Array(repeating: color, count: max(Int(mode.colorsMin), 1))
            }
            if mode.flags.contains(.brightness), let brightness = action.brightness { mode.brightness = brightness }
            if let speed = action.speed { mode.speed = speed }
            if let direction = action.direction { mode.direction = direction }
            try updateMode(device: device.index, mode: mode)
            Thread.sleep(forTimeInterval: 0.2)
            if mode.colorMode == .perLed || mode.name.compare("Direct", options: .caseInsensitive) == .orderedSame {
                let leds = action.restoreLeds ?? (action.color.map { Array(repeating: $0, count: max(device.leds.count, 1)) })
                if let leds, !leds.isEmpty { try updateLeds(device: device.index, colors: leds) }
            }
            let observed = try devices()
            let again = assignKeys(observed)
            guard let idx = again.firstIndex(of: key), observed[idx].active == mode.index || device.detail == "GALAX / KFA2 RTX GPU" else {
                results.append(DeviceResult(key: key, name: device.name, outcome: "failed", reason: "verify-failed"))
                continue
            }
            results.append(DeviceResult(key: key, name: device.name, outcome: "done", reason: action.reason))
            saved.applied[key] = power
        }
        if updatePower { saved.power = power }
        return results
    }
}
