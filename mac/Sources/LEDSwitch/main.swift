import AppKit
import LEDCore
import ServiceManagement
import SwiftUI

let korean = Locale.preferredLanguages.first?.hasPrefix("ko") ?? false
func S(_ ko: String, _ en: String) -> String { korean ? ko : en }

private let foreignPort = 6742
private var closeAfter: Double?

func supportDir() -> URL {
    FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("LED Switch", isDirectory: true)
}

func bundledOpenRGB() -> URL? {
    let arch: String
    #if arch(arm64)
    arch = "arm64"
    #else
    arch = "x86_64"
    #endif
    guard let url = Bundle.main.resourceURL?.appendingPathComponent("OpenRGB/\(arch)/OpenRGB.app/Contents/MacOS/OpenRGB"),
          FileManager.default.isExecutableFile(atPath: url.path) else { return nil }
    return url
}

func foreignOpenRGB() -> Bool {
    foreignOpenRGBRunning(ownBundlePath: Bundle.main.bundlePath)
}

func matches(_ device: Device, _ filter: String?) -> Bool {
    guard let filter, !filter.isEmpty else { return true }
    let hay = [device.name, device.vendor, device.detail, device.serial, device.location].joined(separator: "\n")
    return hay.range(of: filter, options: .caseInsensitive) != nil
}

final class Bridge {
    let stateURL: URL
    var saved: SavedState
    var server: OwnedServer?
    var client: SDKClient?
    var appliedThisRun: [String: Power] = [:]
    private let lock = NSLock()
    private var closed = false
    init() {
        stateURL = supportDir().appendingPathComponent("state.json")
        saved = SavedState.load(stateURL)
    }

    func open() throws -> [Device] {
        lock.lock()
        let already = closed
        lock.unlock()
        if already { throw BridgeError.missing }
        if bundledOpenRGB() != nil {
            let bundle = Bundle.main.bundlePath
            for port in ownListenerPorts {
                reapOrphanListener(port: port, bundlePath: bundle)
            }
        }
        let owned: OwnedServer
        let connected: SDKClient
        switch startupAction(foreignRunning: foreignOpenRGB(), foreignPortOpen: portOpen(foreignPort, timeout: 0.3)) {
        case .refuse:
            throw BridgeError.foreign
        case .adopt:
            connected = try SDKClient.connect(port: foreignPort, name: "LED Switch", timeout: 3)
            owned = OwnedServer(port: foreignPort, ownsProcess: false, process: nil)
        case .launch:
            guard let exe = bundledOpenRGB() else { throw BridgeError.missing }
            let config = supportDir().appendingPathComponent("openrgb", isDirectory: true)
            let launched: OwnedServer
            do {
                launched = try launchAcrossPorts(executable: exe, ports: ownListenerPorts, configDirectory: config, timeout: 20, isClosed: { [weak self] in
                    self?.alreadyClosed() ?? true
                }) { [weak self] owned in
                    self?.attach(owned)
                }
            } catch is LaunchClosed {
                throw BridgeError.missing
            }
            var linked: SDKClient?
            var last: Error = ServerError.timeout
            let deadline = Date().addingTimeInterval(15)
            while Date() < deadline && linked == nil {
                do { linked = try SDKClient.connect(port: launched.port, name: "LED Switch", timeout: 2) } catch {
                    last = error
                    Thread.sleep(forTimeInterval: 0.2)
                }
            }
            guard let linked else { launched.stop(); throw last }
            owned = launched
            connected = linked
        }
        lock.lock()
        if closed {
            lock.unlock()
            connected.close()
            owned.stop()
            throw BridgeError.missing
        }
        server = owned
        client = connected
        lock.unlock()
        return try waitDevices()
    }

    func apply(_ power: Power, filter: String?, key: String? = nil, updatePower: Bool = true) throws -> [DeviceResult] {
        guard let client else { throw BridgeError.missing }
        let results = try client.apply(saved: &saved, power: power, updatePower: updatePower) { id, device in
            if let key { return id == key }
            return matches(device, filter)
        }
        if results.contains(where: { $0.outcome == "done" }) { server?.markWrote() }
        for result in results where result.outcome == "done" { appliedThisRun[result.key] = power }
        try saved.save(stateURL)
        return results
    }

    func alreadyClosed() -> Bool {
        lock.lock()
        defer { lock.unlock() }
        return closed
    }

    func attach(_ owned: OwnedServer) {
        lock.lock()
        let stopNow = closed
        if !stopNow { server = owned }
        lock.unlock()
        if stopNow { owned.stop() }
    }

    func close() {
        lock.lock()
        closed = true
        let current = client
        let owned = server
        client = nil
        server = nil
        lock.unlock()
        current?.close()
        owned?.stop()
    }

    private func waitDevices() throws -> [Device] {
        guard let client else { throw BridgeError.missing }
        var last: [String] = []
        var stable = 0
        var latest: [Device] = []
        let deadline = Date().addingTimeInterval(20)
        let emptyDeadline = Date().addingTimeInterval(8)
        while Date() < deadline {
            latest = try client.devices()
            let keys = assignKeys(latest)
            if latest.isEmpty {
                if Date() > emptyDeadline { return latest }
            } else if keys == last {
                stable += 1
                if stable >= 2 { return latest }
            } else {
                stable = 0
                last = keys
            }
            Thread.sleep(forTimeInterval: 0.4)
        }
        return latest
    }
}

enum BridgeError: Error { case foreign, missing }

func printDevices(_ devices: [Device]) {
    let keys = assignKeys(devices)
    print("count=\(devices.count)")
    for (key, device) in zip(keys, devices) {
        let mode = device.activeMode?.name ?? "-"
        print("key=\(key)\tname=\(device.name)\tvendor=\(device.vendor)\tlocation=\(device.location)\tmode=\(mode)\ton=\(deviceIsOn(device))")
    }
}

func runHeadless(_ command: String, filter: String?) -> Int32 {
    let bridge = Bridge()
    let signals = SignalWatch()
    signals.install(queue: .global()) {
        bridge.close()
        exit(0)
    }
    defer {
        signals.cancel()
        bridge.close()
    }
    let devices: [Device]
    do { devices = try bridge.open() } catch BridgeError.foreign {
        fputs("foreign\n", stderr)
        return 3
    } catch {
        fputs("connect-failed \(error)\n", stderr)
        return 2
    }
    if command == "--list" {
        printDevices(devices)
        return 0
    }
    let chosen = zip(assignKeys(devices), devices).filter { matches($0.1, filter) }
    if chosen.isEmpty {
        printDevices(devices)
        print("match=0")
        return 4
    }
    let steps: [Power] = command == "--on" ? [.on] : command == "--off" ? [.off] : [.off, .on, .off]
    for power in steps {
        do {
            let results = try bridge.apply(power, filter: filter, updatePower: filter == nil)
            let now = try bridge.client?.devices() ?? []
            print("step=\(power.rawValue)")
            for result in results { print("result=\(result.name)\t\(result.outcome)\t\(result.reason)") }
            printDevices(now)
        } catch {
            fputs("apply-failed \(error)\n", stderr)
            return 2
        }
    }
    return 0
}

struct Row: Identifiable, Equatable {
    var id: String
    var name: String
    var display: LightDisplay
    var leftOut: Bool
}

final class Model: ObservableObject {
    @Published var rows: [Row] = []
    @Published var message = S("장치를 찾는 중이에요.", "Looking for devices…")
    @Published var busy = true
    @Published var loginOff = false
    @Published var phase: Banner = .searching
    private let bridge = Bridge()
    private let queue = DispatchQueue(label: "ledswitch.work")
    private var started = false

    func begin() {
        if started { return }
        started = true
        loginOff = SMAppService.mainApp.status == .enabled
        let applyOff = launchedAtLogin() && loginOff
        queue.async { [weak self] in self?.load(applyOff: applyOff) }
    }

    func turnOff() { run(.off) }
    func turnOn() { run(.on) }

    func setLeftOut(_ key: String, _ out: Bool) {
        busy = true
        queue.async { [weak self] in
            guard let self else { return }
            do {
                var results: [DeviceResult] = []
                if out && self.bridge.saved.power == .off {
                    results += try self.bridge.apply(.on, filter: nil, key: key, updatePower: false)
                }
                if out {
                    if !self.bridge.saved.excluded.contains(key) { self.bridge.saved.excluded.append(key) }
                } else {
                    self.bridge.saved.excluded.removeAll { $0 == key }
                    if self.bridge.saved.power == .off {
                        results += try self.bridge.apply(.off, filter: nil, key: key, updatePower: false)
                    }
                }
                try self.bridge.saved.save(self.bridge.stateURL)
                self.refresh(phase: .ready, problems: results)
            } catch {
                self.refresh(phase: .failed, problems: [])
            }
        }
    }

    func shutdown() { bridge.close() }

    private func run(_ power: Power) {
        busy = true
        message = power == .off ? S("끄는 중이에요.", "Turning lights off…") : S("켜는 중이에요.", "Turning lights back on…")
        queue.async { [weak self] in
            guard let self else { return }
            do {
                let results = try self.bridge.apply(power, filter: nil)
                self.refresh(phase: .ready, problems: results)
            } catch {
                self.refresh(phase: .failed, problems: [])
            }
        }
    }

    private func load(applyOff: Bool) {
        do {
            _ = try bridge.open()
            let problems = applyOff ? try bridge.apply(.off, filter: nil) : []
            refresh(phase: .ready, problems: problems)
        } catch BridgeError.foreign {
            refresh(phase: .foreign)
        } catch {
            refresh(phase: .failed)
        }
    }

    private func refresh(phase requested: Banner, problems: [DeviceResult] = []) {
        var listFailed = false
        let devices: [Device]
        if requested == .failed || requested == .foreign {
            devices = []
        } else if let client = bridge.client {
            do { devices = try client.devices() } catch {
                listFailed = true
                devices = []
            }
        } else {
            listFailed = true
            devices = []
        }
        let keys = assignKeys(devices)
        let rows = zip(keys, devices).map { key, device in
            Row(id: key, name: device.name,
                display: lightDisplay(device: device, saved: bridge.saved.applied[key], appliedThisRun: bridge.appliedThisRun[key]),
                leftOut: bridge.saved.excluded.contains(key))
        }
        let phase = presentedPhase(requested: requested, listFailed: listFailed, deviceCount: rows.count)
        let names = problemNames(problems)
        let text: String
        if phase == .ready && !names.isEmpty {
            let joined = names.joined(separator: ", ")
            text = S("\(joined) 불빛을 바꾸지 못했어요.", "Couldn't change the lights on \(joined).")
        } else {
            switch phase {
            case .searching: text = S("장치를 찾는 중이에요.", "Looking for devices…")
            case .empty: text = S("불빛을 바꿀 수 있는 장치를 못 찾았어요. 맥북 키보드 조명과 애플 제품은 대상이 아니에요.", "No device with lights I can change. MacBook keyboard backlight and Apple products are not supported.")
            case .failed: text = S("불빛 프로그램에 연결하지 못했어요.", "Couldn't connect to the lighting program.")
            case .foreign: text = S("이미 켜져 있는 불빛 프로그램은 건드리지 않았어요.", "Left the lighting program that was already open alone.")
            case .ready: text = ""
            }
        }
        DispatchQueue.main.async {
            self.rows = rows
            self.message = text
            self.phase = phase
            self.busy = false
        }
    }
}

func launchedAtLogin() -> Bool {
    LEDCore.launchedAtLogin(event: NSAppleEventManager.shared().currentAppleEvent)
}

struct ContentView: View {
    @ObservedObject var model: Model
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if model.rows.isEmpty {
                Text(model.message).fixedSize(horizontal: false, vertical: true)
            } else {
                ScrollView {
                    VStack(spacing: 8) {
                        ForEach(model.rows) { row in
                            HStack {
                                Text(row.name).lineLimit(1)
                                Spacer()
                                Text(lightLabel(row.display)).foregroundStyle(.secondary)
                                Toggle(S("빼 둠", "Left out"), isOn: Binding(
                                    get: { row.leftOut },
                                    set: { model.setLeftOut(row.id, $0) }
                                ))
                                .toggleStyle(.checkbox)
                                .disabled(model.busy)
                            }
                        }
                    }
                }
                if !model.message.isEmpty { Text(model.message).font(.system(size: 13)).foregroundStyle(.secondary) }
            }
            HStack(spacing: 8) {
                big(S("모두 끄기", "Turn all off")) { model.turnOff() }
                big(S("다시 켜기", "Turn back on")) { model.turnOn() }
            }
            .frame(height: 56)
            Toggle(S("로그인할 때 다시 끄기", "Turn off again at login"), isOn: Binding(
                get: { model.loginOff },
                set: { model.setLogin($0) }
            ))
            .disabled(model.busy)
            Spacer(minLength: 0)
        }
        .padding(18)
        .frame(width: 460, height: 420)
    }

    private func big(_ title: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 16, weight: .semibold))
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .buttonStyle(TallButtonStyle())
        .frame(maxWidth: .infinity, minHeight: 56, maxHeight: 56)
        .disabled(!actionsEnabled(phase: model.phase, busy: model.busy))
    }
}

struct TallButtonStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        TallButtonFace(configuration: configuration)
    }
}

private struct TallButtonFace: View {
    let configuration: ButtonStyleConfiguration
    @Environment(\.isEnabled) private var isEnabled

    var body: some View {
        configuration.label
            .foregroundStyle(Color.white.opacity(isEnabled ? 1 : 0.55))
            .frame(maxWidth: .infinity, minHeight: 56, maxHeight: 56)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(background)
            )
    }

    private var background: Color {
        if !isEnabled { return Color(white: 0.62) }
        if configuration.isPressed { return Color.accentColor.opacity(0.75) }
        return Color.accentColor
    }
}

func lightLabel(_ display: LightDisplay) -> String {
    switch display {
    case .on: return S("켜짐", "On")
    case .off: return S("꺼짐", "Off")
    case .unknown: return S("모름", "Unknown")
    }
}

extension Model {
    func setLogin(_ on: Bool) {
        do {
            if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
            loginOff = SMAppService.mainApp.status == .enabled
            bridge.saved.loginOff = loginOff
            try? bridge.saved.save(bridge.stateURL)
            if on && !loginOff {
                message = S("로그인 항목은 시스템 설정에서 허용해야 해요.", "Allow the login item in System Settings.")
            }
        } catch {
            loginOff = false
            message = S("로그인 항목을 바꾸지 못했어요.", "Couldn't change the login item.")
        }
    }
}

final class SignalWatch {
    private var sources: [DispatchSourceSignal] = []
    func install(queue: DispatchQueue = .main, _ handler: @escaping () -> Void) {
        for sig in [SIGTERM, SIGINT, SIGHUP] {
            signal(sig, SIG_IGN)
            let source = DispatchSource.makeSignalSource(signal: sig, queue: queue)
            source.setEventHandler(handler: handler)
            source.resume()
            sources.append(source)
        }
    }
    func cancel() { sources.forEach { $0.cancel() }; sources.removeAll() }
}

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate {
    let model = Model()
    let signals = SignalWatch()
    var window: NSWindow!
    private var signaled = false

    func applicationDidFinishLaunching(_: Notification) {
        window = NSWindow(contentRect: .zero, styleMask: [.titled, .closable, .miniaturizable], backing: .buffered, defer: false)
        window.title = S("LED 스위치", "LED Switch")
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: ContentView(model: model))
        window.setContentSize(NSSize(width: 460, height: 420))
        window.center()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        model.begin()
        signals.install { [weak self] in
            guard let self, !self.signaled else { return }
            self.signaled = true
            self.model.shutdown()
            NSApp.terminate(nil)
        }
        if let delay = closeAfter {
            Timer.scheduledTimer(withTimeInterval: delay, repeats: false) { _ in
                Task { @MainActor in self.window.close() }
            }
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_: NSApplication) -> Bool { true }
    func applicationWillTerminate(_: Notification) { model.shutdown() }
}

@MainActor func menu() -> NSMenu {
    let bar = NSMenu()
    let item = NSMenuItem()
    let sub = NSMenu()
    sub.addItem(withTitle: S("LED 스위치 숨기기", "Hide LED Switch"), action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
    sub.addItem(withTitle: S("LED 스위치 종료", "Quit LED Switch"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
    item.submenu = sub
    bar.addItem(item)
    return bar
}

let args = Array(CommandLine.arguments.dropFirst())
if let command = args.first, ["--list", "--off", "--on", "--cycle"].contains(command) {
    exit(runHeadless(command, filter: args.dropFirst().first))
} else if args.count == 2, args[0] == "--close-after", let delay = Double(args[1]) {
    closeAfter = delay
}

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.setActivationPolicy(.regular)
    app.mainMenu = menu()
    app.delegate = delegate
    // NSApplication 은 delegate 를 약하게만 쥔다. 붙들지 않으면 창을 닫아도 앱이 안 꺼진다.
    withExtendedLifetime(delegate) { app.run() }
    delegate.model.shutdown()
}
