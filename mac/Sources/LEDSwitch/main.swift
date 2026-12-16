import AppKit
import LEDCore
import ServiceManagement
import SwiftUI

let korean = Locale.preferredLanguages.first?.hasPrefix("ko") ?? false
func S(_ ko: String, _ en: String) -> String { korean ? ko : en }

private let ownPort = 26742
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
    let mine = Bundle.main.bundlePath
    return NSWorkspace.shared.runningApplications.contains { app in
        guard app.executableURL?.lastPathComponent == "OpenRGB" else { return false }
        let path = app.bundleURL?.path ?? app.executableURL?.path ?? ""
        return !path.hasPrefix(mine)
    }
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
            let launched = try OwnedServer.launch(executable: exe, port: ownPort, configDirectory: config, timeout: 20)
            var linked: SDKClient?
            var last: Error = ServerError.timeout
            let deadline = Date().addingTimeInterval(15)
            while Date() < deadline && linked == nil {
                do { linked = try SDKClient.connect(port: ownPort, name: "LED Switch", timeout: 2) } catch {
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
        try? saved.save(stateURL)
        return results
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
    defer { bridge.close() }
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
    var on: Bool
    var leftOut: Bool
}

final class Model: ObservableObject {
    @Published var rows: [Row] = []
    @Published var message = S("장치를 찾는 중이에요.", "Looking for devices…")
    @Published var busy = true
    @Published var loginOff = false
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
            if out && self.bridge.saved.power == .off {
                _ = try? self.bridge.apply(.on, filter: nil, key: key, updatePower: false)
            }
            if out {
                if !self.bridge.saved.excluded.contains(key) { self.bridge.saved.excluded.append(key) }
            } else {
                self.bridge.saved.excluded.removeAll { $0 == key }
                if self.bridge.saved.power == .off {
                    _ = try? self.bridge.apply(.off, filter: nil, key: key, updatePower: false)
                }
            }
            try? self.bridge.saved.save(self.bridge.stateURL)
            self.refresh(phase: .ready)
        }
    }

    func shutdown() { bridge.close() }

    private func run(_ power: Power) {
        busy = true
        message = power == .off ? S("끄는 중이에요.", "Turning lights off…") : S("켜는 중이에요.", "Turning lights back on…")
        queue.async { [weak self] in
            guard let self else { return }
            do { _ = try self.bridge.apply(power, filter: nil) } catch { }
            self.refresh(phase: .ready)
        }
    }

    private func load(applyOff: Bool) {
        do {
            _ = try bridge.open()
            if applyOff { _ = try bridge.apply(.off, filter: nil) }
            refresh(phase: .ready)
        } catch BridgeError.foreign {
            refresh(phase: .foreign)
        } catch {
            refresh(phase: .failed)
        }
    }

    private func refresh(phase: Banner) {
        let devices = (try? bridge.client?.devices()) ?? []
        let keys = assignKeys(devices)
        let rows = zip(keys, devices).map { key, device in
            Row(id: key, name: device.name, on: deviceIsOn(device), leftOut: bridge.saved.excluded.contains(key))
        }
        let text: String
        switch banner(deviceCount: rows.count, phase: phase) {
        case .searching: text = S("장치를 찾는 중이에요.", "Looking for devices…")
        case .empty: text = S("불빛을 바꿀 수 있는 장치를 못 찾았어요. 맥북 키보드 조명과 애플 제품은 대상이 아니에요.", "No device with lights I can change. MacBook keyboard backlight and Apple products are not supported.")
        case .failed: text = S("불빛 프로그램에 연결하지 못했어요.", "Couldn't connect to the lighting program.")
        case .foreign: text = S("이미 켜져 있는 불빛 프로그램은 건드리지 않았어요.", "Left the lighting program that was already open alone.")
        case .ready: text = ""
        }
        DispatchQueue.main.async {
            self.rows = rows
            self.message = text
            self.busy = false
        }
    }
}

func launchedAtLogin() -> Bool {
    guard let event = NSAppleEventManager.shared().currentAppleEvent else { return false }
    return event.eventID == AEEventID(0x6F617070) && event.paramDescriptor(forKeyword: AEKeyword(0x6C676974)) != nil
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
                                Text(row.on ? S("켜짐", "On") : S("꺼짐", "Off")).foregroundStyle(.secondary)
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
            Text(title).font(.system(size: 16, weight: .semibold)).frame(maxWidth: .infinity, minHeight: 56)
        }
        .disabled(model.busy)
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

@MainActor final class AppDelegate: NSObject, NSApplicationDelegate {
    let model = Model()
    var window: NSWindow!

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
