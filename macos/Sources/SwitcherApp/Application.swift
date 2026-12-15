import AppKit
import SwitcherCore

@main
@MainActor
enum Application {
    static func main() {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        let delegate = AppDelegate()
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var model: AppModel!
    private var switcher: SwitcherController!
    private var preferences: SettingsController?
    private var statusItem: NSStatusItem!
    private let statusMenu = NSMenu()
    private let arguments = ProcessInfo.processInfo.arguments
    private var displayedLanguage = "ru"

    func applicationDidFinishLaunching(_ notification: Notification) {
        let demo = arguments.contains("--demo")
        if !demo, let bundle = Bundle.main.bundleIdentifier,
           let other = NSRunningApplication.runningApplications(withBundleIdentifier: bundle).first(where: { $0.processIdentifier != ProcessInfo.processInfo.processIdentifier }) {
            DistributedNotificationCenter.default().postNotificationName(Notification.Name("app.vscodeswitcher.show"), object: nil)
            _ = other.activate(options: [])
            NSApp.terminate(nil); return
        }
        model = AppModel(demo: demo, permissionPreview: demo && arguments.contains("--permission-preview"))
        if demo, let index = arguments.firstIndex(of: "--mode"), arguments.indices.contains(index + 1), let mode = DisplayMode(rawValue: arguments[index + 1]) { model.settings.mode = mode }
        if demo, let index = arguments.firstIndex(of: "--theme"), arguments.indices.contains(index + 1), let theme = ThemeChoice(rawValue: arguments[index + 1]) { model.settings.theme = theme }
        AppLanguage.current = model.settings.language
        displayedLanguage = model.settings.language
        switcher = SwitcherController(model: model)
        switcher.openSettings = { [weak self] in self?.openSettings() }
        model.showPanel = { [weak self] in self?.switcher.open() }
        model.beforeActivate = { [weak self] in self?.switcher.hideAfterSwitch() }
        model.onChange = { [weak self] in self?.switcher.render(); self?.updateStatus() }
        model.onSettingsChanged = { [weak self] in
            guard let self else { return }
            if displayedLanguage != model.settings.language {
                displayedLanguage = model.settings.language
                DispatchQueue.main.async { [weak self] in self?.rebuildForLanguage() }
            } else { switcher.applySettings(); preferences?.sync() }
        }
        buildMenus()
        DistributedNotificationCenter.default().addObserver(self, selector: #selector(show), name: Notification.Name("app.vscodeswitcher.show"), object: nil)
        model.start()
        // Login starts quietly; a regular launch opens the panel.
        let launchedAtLogin = NSAppleEventManager.shared().currentAppleEvent?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
        if !launchedAtLogin { switcher.open() }
        if demo, let index = arguments.firstIndex(of: "--snapshot"), arguments.indices.contains(index + 1) {
            let path = arguments[index + 1]
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.7) { [weak self] in self?.snapshot(to: path) }
        }
    }
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool { switcher?.open(); return true }
    func applicationWillTerminate(_ notification: Notification) {
        switcher?.savePlacement(); model?.stop()
        DistributedNotificationCenter.default().removeObserver(self)
    }
    private func buildMenus() {
        let appMenu = NSMenu()
        appMenu.addItem(ActionMenuItem(L("Окна VS Code")) { [weak self] in self?.switcher.open() })
        appMenu.addItem(ActionMenuItem(L("Настройки…"), key: ",") { [weak self] in self?.openSettings() })
        appMenu.addItem(.separator())
        appMenu.addItem(ActionMenuItem(L("Завершить VS Code Switcher"), key: "q") { NSApp.terminate(nil) })
        let main = NSMenu(); let appItem = NSMenuItem(); appItem.submenu = appMenu; main.addItem(appItem)
        let editMenu = NSMenu(title: L("Правка"))
        for (title, action, key) in [(L("Отменить"), Selector(("undo:")), "z"), (L("Вырезать"), #selector(NSText.cut(_:)), "x"), (L("Скопировать"), #selector(NSText.copy(_:)), "c"), (L("Вставить"), #selector(NSText.paste(_:)), "v"), (L("Выбрать всё"), #selector(NSText.selectAll(_:)), "a")] {
            editMenu.addItem(withTitle: title, action: action, keyEquivalent: key)
        }
        let editItem = NSMenuItem(); editItem.submenu = editMenu; main.addItem(editItem); NSApp.mainMenu = main
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.image = NSImage(systemSymbolName: "rectangle.stack", accessibilityDescription: L("Окна VS Code"))
        statusItem.button?.image?.isTemplate = true
        statusItem.button?.toolTip = L("Окна VS Code")
        statusMenu.delegate = self; statusItem.menu = statusMenu
    }
    private func updateStatus() {
        let count = model.windows.filter(\.needsAttention).count
        statusItem?.button?.title = count > 0 ? " \(count)" : ""
        statusItem?.button?.toolTip = "\(L("Окна VS Code")) · \(L("Окон")): \(model.windows.count) · \(model.settings.hotKeyLabel)"
    }
    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        if !model.trusted {
            menu.addItem(ActionMenuItem(L("Разрешить доступ к окнам…")) { [weak self] in self?.switcher.open(); self?.model.requestAccess() })
        } else if model.windows.isEmpty {
            let item = NSMenuItem(title: L("Открытых окон VS Code нет"), action: nil, keyEquivalent: ""); item.isEnabled = false; menu.addItem(item)
        }
        let counts = Dictionary(grouping: model.windows, by: { $0.title.project }).mapValues(\.count)
        for info in model.windows {
            let label = info.localizedProject + (counts[info.title.project, default: 0] > 1 ? " — " + info.localizedSubtitle + (info.title.remote.isEmpty ? "" : " · " + info.title.remote) : "")
            let item = ActionMenuItem(label) { [weak self] in self?.model.activate(info.id) }
            item.toolTip = info.rawTitle
            if info.isFocused { item.state = .on }
            if info.needsAttention {
                let dot = NSImage(systemSymbolName: "circle.fill", accessibilityDescription: L("Требует внимания"))
                item.image = dot
                item.attributedTitle = NSAttributedString(string: label, attributes: [.foregroundColor: info.manuallyMarked || info.attention.kind == .question ? NSColor.systemBlue : NSColor.systemOrange])
            }
            menu.addItem(item)
        }
        menu.addItem(.separator())
        menu.addItem(ActionMenuItem(L("Открыть список окон")) { [weak self] in self?.switcher.open() })
        menu.addItem(ActionMenuItem(L("Настройки…")) { [weak self] in self?.openSettings() })
        menu.addItem(ActionMenuItem(L("Обновить")) { [weak self] in self?.model.refresh() })
        menu.addItem(.separator())
        menu.addItem(ActionMenuItem(L("Выход"), key: "q") { NSApp.terminate(nil) })
        model.refresh()
    }
    private func rebuildForLanguage() {
        let panelVisible = switcher.panel.isVisible
        let settingsVisible = preferences?.window?.isVisible == true
        let frame = switcher.panel.frame
        switcher.panel.orderOut(nil)
        preferences?.window?.orderOut(nil)
        preferences = nil
        NSStatusBar.system.removeStatusItem(statusItem)
        switcher = SwitcherController(model: model)
        switcher.panel.setFrame(frame, display: true)
        switcher.openSettings = { [weak self] in self?.openSettings() }
        buildMenus()
        updateStatus()
        if panelVisible { switcher.open() }
        if settingsVisible { openSettings() }
        model.refresh()
    }
    private func openSettings() {
        if preferences == nil { preferences = SettingsController(model: model) { [weak self] in self?.switcher.setMode($0) } }
        preferences?.open()
    }
    @objc private func show() { switcher?.open() }
    private func snapshot(to path: String) {
        let view: NSView
        if arguments.contains("--settings") { openSettings(); view = preferences!.window!.contentView! }
        else { view = switcher.root }
        if arguments.contains("--tiny") { switcher.panel.setContentSize(NSSize(width: 68, height: 56)) }
        if arguments.contains("--permission-small") && arguments.contains("--permission-preview") { switcher.panel.setContentSize(NSSize(width: 510, height: 370)) }
        view.layoutSubtreeIfNeeded()
        guard let bitmap = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { NSApp.terminate(nil); return }
        view.cacheDisplay(in: view.bounds, to: bitmap)
        do {
            guard let data = bitmap.representation(using: .png, properties: [:]) else { throw CocoaError(.fileWriteUnknown) }
            try data.write(to: URL(fileURLWithPath: path))
            print("Snapshot: \(path)")
        } catch { fputs("Snapshot failed: \(error)\n", stderr) }
        NSApp.terminate(nil)
    }
}
