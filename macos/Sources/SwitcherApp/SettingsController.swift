import AppKit
import Carbon
import ServiceManagement
import SwitcherCore

@MainActor
final class ActionButton: NSButton {
    var handler: (() -> Void)?
    convenience init(_ title: String, handler: @escaping () -> Void) {
        self.init(title: title, target: nil, action: nil)
        self.handler = handler; target = self; action = #selector(invoke)
    }
    @objc private func invoke() { handler?() }
}

@MainActor
final class ShortcutRecorder: NSButton {
    var onCapture: ((UInt32, UInt32, String) -> Void)?
    var recording = false
    var savedTitle = ""
    override var acceptsFirstResponder: Bool { true }
    @objc func beginRecording() {
        savedTitle = title; recording = true; title = L("Нажмите сочетание…")
        window?.makeFirstResponder(self)
    }
    override func keyDown(with event: NSEvent) {
        guard recording else { super.keyDown(with: event); return }
        if event.keyCode == 53 { title = savedTitle; recording = false; return }
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        let count = [NSEvent.ModifierFlags.command, .control, .option].filter { flags.contains($0) }.count
        guard count >= 2, let key = event.charactersIgnoringModifiers, !key.isEmpty else { NSSound.beep(); return }
        var modifiers: UInt32 = 0
        var label = ""
        if flags.contains(.control) { modifiers |= UInt32(controlKey); label += "⌃" }
        if flags.contains(.option) { modifiers |= UInt32(optionKey); label += "⌥" }
        if flags.contains(.shift) { modifiers |= UInt32(shiftKey); label += "⇧" }
        if flags.contains(.command) { modifiers |= UInt32(cmdKey); label += "⌘" }
        label += key.uppercased()
        recording = false; onCapture?(UInt32(event.keyCode), modifiers, label)
    }
    override func resignFirstResponder() -> Bool { if recording { title = savedTitle; recording = false }; return super.resignFirstResponder() }
}

@MainActor
final class SettingsController: NSWindowController {
    private let model: AppModel
    private let setMode: (DisplayMode) -> Void
    private var controls: [String: NSButton] = [:]
    private let language = NSPopUpButton()
    private let theme = NSPopUpButton()
    private let mode = NSPopUpButton()
    private let shortcut = ShortcutRecorder(title: "", target: nil, action: nil)
    private let login = NSButton(checkboxWithTitle: L("Запускать при входе в macOS"), target: nil, action: nil)
    private let loginStatus = NSTextField(wrappingLabelWithString: "")

    init(model: AppModel, setMode: @escaping (DisplayMode) -> Void) {
        self.model = model; self.setMode = setMode
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 510, height: 660), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        super.init(window: window)
        window.contentView = LayoutView(frame: window.contentView!.bounds)
        window.title = L("Настройки"); window.isReleasedWhenClosed = false
        let stack = NSStackView(); stack.orientation = .vertical; stack.alignment = .leading; stack.spacing = 17
        stack.translatesAutoresizingMaskIntoConstraints = false
        window.contentView!.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.leadingAnchor.constraint(equalTo: window.contentView!.leadingAnchor, constant: 26),
            stack.trailingAnchor.constraint(equalTo: window.contentView!.trailingAnchor, constant: -26),
            stack.topAnchor.constraint(equalTo: window.contentView!.topAnchor, constant: 26)
        ])
        let heading = NSTextField(labelWithString: L("Поведение и внешний вид")); heading.font = .systemFont(ofSize: 20, weight: .semibold)
        stack.addArrangedSubview(heading)
        addToggle("top", title: L("Поверх остальных окон"), to: stack) { $0.alwaysOnTop = $1 }
        addToggle("keep", title: L("Не скрывать после выбора окна"), to: stack) { $0.keepOpen = $1 }
        addToggle("spaces", title: L("Показывать на всех рабочих столах"), to: stack) { $0.allSpaces = $1 }
        addToggle("avatars", title: L("Аватары в мини-панели"), to: stack) { $0.showAvatars = $1 }
        addToggle("attention", title: L("Определять вопросы и ответы Claude Code"), to: stack) { $0.detectAttention = $1 }
        let explanation = NSTextField(wrappingLabelWithString: L("Автоопределение зависит от интерфейса расширения. Ручная отметка доступна в меню проекта."))
        explanation.font = .systemFont(ofSize: 11); explanation.textColor = .secondaryLabelColor
        stack.addArrangedSubview(explanation)
        for title in [L("Системная"), L("Светлая"), L("Тёмная")] { theme.addItem(withTitle: title) }
        theme.target = self; theme.action = #selector(changeTheme)
        for value in DisplayMode.allCases { mode.addItem(withTitle: value.title) }
        mode.target = self; mode.action = #selector(modeSelectionChanged)
        language.addItem(withTitle: L("Системный язык"))
        for item in AppLanguage.available { language.addItem(withTitle: item.name + (AppLanguage.isPartial(item.code) ? " *" : AppLanguage.needsReview(item.code) ? " †" : "")) }
        language.target = self; language.action = #selector(changeLanguage)
        stack.addArrangedSubview(row(L("Язык"), control: language))
        stack.addArrangedSubview(row(L("Вид панели"), control: mode))
        stack.addArrangedSubview(row(L("Тема"), control: theme))
        shortcut.bezelStyle = .rounded
        shortcut.target = shortcut; shortcut.action = #selector(ShortcutRecorder.beginRecording)
        shortcut.toolTip = L("Нажмите и введите сочетание с двумя модификаторами: Control, Option или Command. Escape — отмена.")
        shortcut.setAccessibilityLabel(L("Глобальная горячая клавиша"))
        shortcut.onCapture = { [weak self] code, modifiers, label in
            guard let self else { return }
            let old = model.settings
            if model.demo || model.hotKey.register(code: code, modifiers: modifiers) {
                model.updateSettings { $0.hotKeyCode = code; $0.hotKeyModifiers = modifiers; $0.hotKeyLabel = label }
            } else {
                _ = model.hotKey.register(code: old.hotKeyCode, modifiers: old.hotKeyModifiers)
                let alert = NSAlert(); alert.messageText = L("Это сочетание уже занято"); alert.informativeText = L("Выберите другое. Прежнее сочетание восстановлено."); alert.runModal()
            }
            shortcut.title = model.settings.hotKeyLabel
        }
        stack.addArrangedSubview(row(L("Открыть переключатель"), control: shortcut))
        login.target = self; login.action = #selector(changeLogin)
        stack.addArrangedSubview(login)
        loginStatus.font = .systemFont(ofSize: 11); loginStatus.textColor = .secondaryLabelColor
        stack.addArrangedSubview(loginStatus)
        let actions = NSStackView(); actions.spacing = 12
        let reset = ActionButton(L("Сбросить порядок")) { [weak self] in self?.model.updateSettings { $0.projectOrder = [] }; self?.model.refresh() }
        let access = ActionButton(L("Универсальный доступ…")) { [weak self] in self?.model.openAccessibilitySettings() }
        reset.bezelStyle = .rounded; access.bezelStyle = .rounded
        actions.addArrangedSubview(reset); actions.addArrangedSubview(access); stack.addArrangedSubview(actions)
        sync()
        window.center()
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    private func addToggle(_ key: String, title: String, to stack: NSStackView, update: @escaping (inout Settings, Bool) -> Void) {
        let button = ActionButton(title) {}
        button.setButtonType(.switch)
        button.handler = { [weak self, weak button] in
            guard let self, let button else { return }
            model.updateSettings { update(&$0, button.state == .on) }
            model.refresh()
        }
        controls[key] = button; stack.addArrangedSubview(button)
    }
    private func row(_ title: String, control: NSControl) -> NSView {
        let row = NSStackView(); row.spacing = 12
        let label = NSTextField(labelWithString: title); label.widthAnchor.constraint(equalToConstant: 185).isActive = true
        control.widthAnchor.constraint(equalToConstant: 240).isActive = true
        row.addArrangedSubview(label); row.addArrangedSubview(control); return row
    }
    func sync() {
        let settings = model.settings
        for (key, value) in [("top", settings.alwaysOnTop), ("keep", settings.keepOpen), ("spaces", settings.allSpaces), ("avatars", settings.showAvatars), ("attention", settings.detectAttention)] { controls[key]?.state = value ? .on : .off }
        language.selectItem(at: AppLanguage.available.firstIndex { $0.code == settings.language }.map { $0 + 1 } ?? 0)
        theme.selectItem(at: ThemeChoice.allCases.firstIndex(of: settings.theme) ?? 0)
        mode.selectItem(at: DisplayMode.allCases.firstIndex(of: settings.mode) ?? 0)
        shortcut.title = settings.hotKeyLabel
        window?.appearance = settings.theme == .system ? nil : NSAppearance(named: settings.theme == .dark ? .darkAqua : .aqua)
        let status = SMAppService.mainApp.status
        login.state = status == .enabled || status == .requiresApproval ? .on : .off
        loginStatus.stringValue = status == .requiresApproval ? L("Подтвердите автозапуск в Системных настройках → Основные → Объекты входа.") : L("⌘⌥↑ / ↓ — изменить порядок проектов при пустом поиске.")
    }
    func open() { sync(); if #available(macOS 14, *) { NSApp.activate() } else { NSApp.activate(ignoringOtherApps: true) }; showWindow(nil); window?.makeKeyAndOrderFront(nil) }
    @objc private func changeLanguage() { model.updateSettings { $0.language = language.indexOfSelectedItem == 0 ? "system" : AppLanguage.available[language.indexOfSelectedItem - 1].code } }
    @objc private func changeTheme() { model.updateSettings { $0.theme = ThemeChoice.allCases[theme.indexOfSelectedItem] }; sync() }
    @objc private func modeSelectionChanged() { setMode(DisplayMode.allCases[mode.indexOfSelectedItem]) }
    @objc private func changeLogin() {
        guard !model.demo else { login.state = .off; return }
        Task {
            do {
                if login.state == .on { try SMAppService.mainApp.register() }
                else { try await SMAppService.mainApp.unregister() }
                sync()
                if SMAppService.mainApp.status == .requiresApproval { SMAppService.openSystemSettingsLoginItems() }
            } catch {
                sync()
                let alert = NSAlert(); alert.messageText = L("Не удалось изменить автозапуск"); alert.informativeText = error.localizedDescription; alert.runModal()
            }
        }
    }
}
