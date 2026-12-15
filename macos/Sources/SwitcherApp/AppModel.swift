import AppKit
import ApplicationServices
import SwitcherCore

@MainActor
final class AppModel {
    var settings: Settings
    private(set) var windows: [WindowInfo] = []
    private(set) var trusted = AXIsProcessTrusted()
    var status = ""
    var onChange: (() -> Void)?
    var beforeActivate: (() -> Void)?
    var showPanel: (() -> Void)?
    var onSettingsChanged: (() -> Void)?
    let service = WindowService()
    let hotKey = HotKey()
    private let events = AccessibilityEvents()
    private var timer: Timer?
    private var refreshTask: Task<Void, Never>?
    private var scanTask: Task<Void, Never>?
    private var refreshAgain = false
    private var workspaceTokens: [NSObjectProtocol] = []
    private var manualMarks: Set<UUID> = []
    private var errorUntil = Date.distantPast
    private var settingsWritable = true
    let settingsURL: URL
    let demo: Bool
    let permissionPreview: Bool

    init(demo: Bool = false, permissionPreview: Bool = false) {
        self.demo = demo
        self.permissionPreview = permissionPreview
        settingsURL = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("VSCodeSwitcher/settings.json")
        do { settings = demo ? Settings() : try SettingsPersistence.load(from: settingsURL) }
        catch {
            settings = Settings(); settingsWritable = false
            status = L("Не удалось прочитать настройки. Исходный файл сохранён; новые настройки пока не записываются.")
            errorUntil = .distantFuture
        }
    }

    func start() {
        AppLanguage.current = settings.language
        if demo {
            trusted = !permissionPreview
            windows = ["README.md — Aurora [SSH: staging-server]", "App.swift — Atlas", "ROADMAP.md — Lantern", L("Нет открытой вкладки") + " — Meadow"].map {
                WindowInfo(pid: 0, bundleID: "demo", rawTitle: $0)
            }
            windows[0].attention.apply(AttentionObservation(quality: .complete, prompt: true))
            windows[2].attention.apply(AttentionObservation(quality: .complete, unread: true, composerVisible: true))
            if permissionPreview { windows = []; status = ""; onChange?(); return }
            settings.avatars[windows[0].projectKey] = "🚀"
            settings.avatars[windows[1].projectKey] = "VS"
            status = "\(settings.hotKeyLabel) — \(L("открыть")) · Enter — \(L("перейти")) · Esc — \(L("скрыть"))"
            onChange?(); return
        }
        configureHotKey()
        events.onChange = { [weak self] in self?.refresh() }
        let center = NSWorkspace.shared.notificationCenter
        for name in [NSWorkspace.didLaunchApplicationNotification, NSWorkspace.didTerminateApplicationNotification,
                     NSWorkspace.didActivateApplicationNotification, NSWorkspace.didWakeNotification, NSWorkspace.activeSpaceDidChangeNotification] {
            workspaceTokens.append(center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.refresh() }
            })
        }
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.refresh() }
        }
        timer?.tolerance = 0.3
        refresh()
    }

    func stop() {
        timer?.invalidate(); refreshTask?.cancel(); scanTask?.cancel()
        events.stop(); hotKey.unregister()
        for token in workspaceTokens { NSWorkspace.shared.notificationCenter.removeObserver(token) }
        workspaceTokens.removeAll()
    }

    func refresh() {
        guard !demo else { onChange?(); return }
        if refreshTask != nil { refreshAgain = true; return }
        let wasTrusted = trusted
        trusted = AXIsProcessTrusted()
        if trusted && !wasTrusted { onChange?() }
        guard trusted else {
            scanTask?.cancel(); scanTask = nil
            events.sync([]); windows = []; onChange?(); return
        }
        let accepted: Set<String> = ["com.microsoft.VSCode", "com.microsoft.VSCodeInsiders", "com.vscodium", "com.vscodium.VSCodium"]
        let processes = NSWorkspace.shared.runningApplications.compactMap { app -> EditorProcess? in
            guard let bundle = app.bundleIdentifier, accepted.contains(bundle) else { return nil }
            return EditorProcess(pid: app.processIdentifier, bundleID: bundle, generation: app.launchDate?.timeIntervalSince1970 ?? 0, active: app.isActive)
        }
        events.sync(processes)
        let detect = settings.detectAttention
        refreshTask = Task { [weak self] in
            guard let self else { return }
            let result = await service.refresh(processes: processes, detectAttention: detect)
            guard !Task.isCancelled else { return }
            let previousWindows = windows
            let previousStatus = status
            manualMarks.formIntersection(Set(result.windows.map(\.id)))
            windows = ProjectOrdering.sorted(result.windows, order: settings.projectOrder).map { info in
                var copy = info; copy.manuallyMarked = manualMarks.contains(info.id); return copy
            }
            if Date() > errorUntil {
                status = result.failures > 0 ? L("Некоторые окна временно не отвечают. Повторяем проверку…") : "\(settings.hotKeyLabel) — \(L("открыть")) · Enter — \(L("перейти")) · Esc — \(L("скрыть"))"
            }
            refreshTask = nil
            if windows != previousWindows || status != previousStatus { onChange?() }
            startScan()
            if refreshAgain { refreshAgain = false; refresh() }
        }
    }

    private func startScan() {
        guard settings.detectAttention, scanTask == nil, !windows.isEmpty else { return }
        let count = windows.count
        scanTask = Task { [weak self] in
            guard let self else { return }
            for _ in 0..<count {
                guard !Task.isCancelled, settings.detectAttention, trusted else { break }
                if let scanned = await service.scanNext(), let index = windows.firstIndex(where: { $0.id == scanned.id }) {
                    if windows[index].attention != scanned.attention {
                        windows[index].attention = scanned.attention
                        onChange?()
                    }
                }
                try? await Task.sleep(for: .milliseconds(30))
            }
            scanTask = nil
        }
    }

    func activate(_ id: UUID) {
        guard !demo else { return }
        Task {
            guard let pid = await service.prepareActivation(id), let app = NSRunningApplication(processIdentifier: pid) else {
                report(L("Окно уже закрыто или недоступно. Список обновлён.")); refresh(); return
            }
            beforeActivate?()
            app.unhide()
            let sent: Bool
            if #available(macOS 14, *) {
                NSApp.yieldActivation(to: app)
                sent = app.activate(from: .current, options: [])
            } else { sent = app.activate(options: [.activateIgnoringOtherApps]) }
            var focused = false
            for _ in 0..<3 {
                try? await Task.sleep(for: .milliseconds(180))
                focused = await service.raiseAndCheck(id)
                if focused && app.isActive { break }
            }
            if sent && focused && app.isActive {
                await service.acknowledge(id)
                if let index = windows.firstIndex(where: { $0.id == id }) { windows[index].attention.acknowledge() }
            } else {
                report(L("macOS не подтвердила переключение. Проверьте рабочий стол и доступ «Универсальный доступ»."))
                showPanel?()
            }
            refresh()
        }
    }

    func requestAccess() {
        // Public AX option string; the SDK exports its CFString as mutable C global.
        let options = ["AXTrustedCheckOptionPrompt": true] as CFDictionary
        _ = AXIsProcessTrustedWithOptions(options)
        refresh()
    }
    func openAccessibilitySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") { NSWorkspace.shared.open(url) }
    }
    func configureHotKey() {
        guard !demo else { return }
        hotKey.onPress = { [weak self] in self?.showPanel?() }
        if !hotKey.register(code: settings.hotKeyCode, modifiers: settings.hotKeyModifiers) {
            report(L("Сочетание занято. Выберите другое в настройках или откройте приложение из строки меню."))
        }
    }
    func updateSettings(_ update: (inout Settings) -> Void) {
        update(&settings); AppLanguage.current = settings.language; save(); onSettingsChanged?(); onChange?()
    }
    func save() {
        guard !demo, settingsWritable else { return }
        do { try SettingsPersistence.save(settings, to: settingsURL) }
        catch { report("\(L("Не удалось сохранить настройки")): \(error.localizedDescription)") }
    }
    func report(_ message: String) {
        status = message; errorUntil = Date().addingTimeInterval(20); onChange?()
    }
    func mark(_ id: UUID) {
        if manualMarks.contains(id) { manualMarks.remove(id) } else { manualMarks.insert(id) }
        if let index = windows.firstIndex(where: { $0.id == id }) { windows[index].manuallyMarked = manualMarks.contains(id) }
        onChange?()
    }
    func reorder(key: String, before anchor: String?) {
        settings.projectOrder = ProjectOrdering.moving(key: key, before: anchor, windows: windows, saved: settings.projectOrder)
        windows = ProjectOrdering.sorted(windows, order: settings.projectOrder)
        save(); onChange?()
    }
}
