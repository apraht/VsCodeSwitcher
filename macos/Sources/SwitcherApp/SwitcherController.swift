import AppKit
import SwitcherCore

@MainActor
final class ActionMenuItem: NSMenuItem {
    private var handler: () -> Void
    init(_ title: String, key: String = "", handler: @escaping () -> Void) {
        self.handler = handler
        super.init(title: title, action: #selector(invoke), keyEquivalent: key)
        target = self
    }
    required init(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    @objc private func invoke() { handler() }
}

@MainActor
final class SwitcherPanel: NSPanel {
    var onKey: ((NSEvent) -> Bool)?
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
    override func keyDown(with event: NSEvent) { if onKey?(event) != true { super.keyDown(with: event) } }
    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        if event.modifierFlags.contains([.command, .option]), [123, 124, 125, 126].contains(event.keyCode) { return onKey?(event) ?? false }
        return super.performKeyEquivalent(with: event)
    }
    override func cancelOperation(_ sender: Any?) { orderOut(nil) }
}

@MainActor
final class LayoutView: NSView {
    var onLayout: (() -> Void)?
    override var isFlipped: Bool { true }
    override var isOpaque: Bool { true }
    override func draw(_ dirtyRect: NSRect) { NSColor.windowBackgroundColor.setFill(); dirtyRect.fill() }
    override func layout() { super.layout(); onLayout?() }
}

@MainActor
final class StripHandle: NSView {
    var locked = false
    var resize = false
    var onMenu: (() -> NSMenu)?
    private var initial = NSRect.zero
    private var origin = NSPoint.zero
    override func draw(_ dirtyRect: NSRect) {
        NSColor.tertiaryLabelColor.setFill()
        for y in stride(from: bounds.midY - 6, through: bounds.midY + 6, by: 6) {
            NSBezierPath(ovalIn: NSRect(x: bounds.midX - 1, y: y, width: 2, height: 2)).fill()
        }
    }
    override func resetCursorRects() { if !locked { addCursorRect(bounds, cursor: resize ? .resizeLeftRight : .openHand) } }
    override func mouseDown(with event: NSEvent) {
        guard !locked, let window else { return }
        initial = window.frame; origin = window.convertPoint(toScreen: event.locationInWindow)
    }
    override func mouseDragged(with event: NSEvent) {
        guard !locked, let window else { return }
        let location = window.convertPoint(toScreen: event.locationInWindow)
        if !resize {
            window.setFrameOrigin(NSPoint(x: initial.minX + location.x - origin.x, y: initial.minY + location.y - origin.y))
            return
        }
        let delta = location.x - origin.x
        var rect = initial; rect.size.width = max(window.minSize.width, initial.width + delta)
        if let screen = window.screen { rect.size.width = min(rect.width, screen.visibleFrame.maxX - rect.minX) }
        window.setFrame(rect, display: true)
    }
    override func menu(for event: NSEvent) -> NSMenu? { onMenu?() }
}

@MainActor
final class SwitcherController: NSWindowController, NSWindowDelegate, NSTableViewDataSource, NSTableViewDelegate, NSSearchFieldDelegate {
    let model: AppModel
    let panel: SwitcherPanel
    let root = LayoutView()
    private let titleLabel = NSTextField(labelWithString: L("Проекты"))
    private let countLabel = NSTextField(labelWithString: "")
    private let search = NSSearchField()
    private let attentionButton = NSButton(title: "", target: nil, action: nil)
    private let footer = NSTextField(labelWithString: "")
    private let modePicker = NSPopUpButton()
    private var pinButton: NSButton!
    private var settingsButton: NSButton!
    private var refreshButton: NSButton!
    private let listScroll = NSScrollView()
    private let table = WindowTable()
    private let badgeScroll = BadgeScrollView()
    private let badges = BadgeDocument()
    private let grip = StripHandle()
    private let resizeHandle = StripHandle()
    private let emptyLabel = NSTextField(wrappingLabelWithString: "")
    private let permissionScroll = NSScrollView()
    private var permissionGuide: PermissionGuideView!
    private var filtered: [WindowInfo] = []
    private var selected: UUID?
    private var onlyAttention = false
    private var applyingGeometry = false
    private var placementWork: DispatchWorkItem?
    private var deferredRender: DispatchWorkItem?
    private var previousMode: DisplayMode?
    private var beforePermissionGuide: NSRect?
    private var lastBadgeWidth: CGFloat = 0
    var openSettings: (() -> Void)?
    private var effectiveMode: DisplayMode { model.trusted ? model.settings.mode : .full }

    init(model: AppModel) {
        self.model = model
        panel = SwitcherPanel(contentRect: NSRect(x: 0, y: 0, width: 620, height: 650), styleMask: [.titled, .closable, .resizable, .nonactivatingPanel], backing: .buffered, defer: false)
        super.init(window: panel)
        panel.title = L("Окна VS Code")
        panel.isReleasedWhenClosed = false; panel.hidesOnDeactivate = false; panel.isFloatingPanel = true
        panel.delegate = self; panel.contentView = root
        panel.onKey = { [weak self] in self?.handleKey($0) ?? false }
        buildUI()
        root.onLayout = { [weak self] in self?.layoutUI() }
        NotificationCenter.default.addObserver(self, selector: #selector(screenChanged), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        applySettings()
        render()
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }

    private func buildUI() {
        titleLabel.font = .systemFont(ofSize: 23, weight: .semibold)
        countLabel.font = .systemFont(ofSize: 11); countLabel.textColor = .secondaryLabelColor; countLabel.alignment = .right
        search.placeholderString = L("Найти проект, вкладку или подключение")
        search.delegate = self; search.sendsSearchStringImmediately = true
        search.setAccessibilityLabel(L("Поиск проектов"))
        attentionButton.bezelStyle = .inline; attentionButton.target = self; attentionButton.action = #selector(toggleAttention)
        footer.font = .systemFont(ofSize: 10); footer.textColor = .secondaryLabelColor
        footer.lineBreakMode = .byTruncatingTail
        for (mode, title) in zip(DisplayMode.allCases, [L("Список"), L("Вертикально"), L("Горизонтально"), L("Лента")]) { modePicker.addItem(withTitle: title); modePicker.lastItem?.representedObject = mode.rawValue }
        modePicker.target = self; modePicker.action = #selector(modeSelectionChanged); modePicker.setAccessibilityLabel(L("Вид панели"))
        pinButton = symbolButton("pin", help: L("Поверх остальных окон"), target: self, action: #selector(togglePin))
        settingsButton = symbolButton("gearshape", help: L("Настройки"), target: self, action: #selector(settingsClicked))
        refreshButton = symbolButton("arrow.clockwise", help: L("Обновить"), target: self, action: #selector(refreshClicked))
        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("project"))
        table.addTableColumn(column); table.headerView = nil; table.rowHeight = 62
        table.style = .inset; table.intercellSpacing = NSSize(width: 0, height: 3)
        table.columnAutoresizingStyle = .lastColumnOnlyAutoresizingStyle
        table.dataSource = self; table.delegate = self; table.target = self; table.action = #selector(rowClicked)
        table.registerForDraggedTypes([projectDragType]); table.setDraggingSourceOperationMask(.move, forLocal: true)
        table.onKey = { [weak self] in self?.handleKey($0) ?? false }
        table.menuForRow = { [weak self] index in
            guard let self, filtered.indices.contains(index) else { return nil }
            return projectMenu(filtered[index])
        }
        listScroll.documentView = table; listScroll.hasVerticalScroller = true; listScroll.drawsBackground = false
        badgeScroll.documentView = badges; badgeScroll.drawsBackground = false
        badgeScroll.autohidesScrollers = true
        badges.onDrop = { [weak self] key, anchor in self?.model.reorder(key: key, before: anchor) }
        badges.onKey = { [weak self] in self?.handleKey($0) ?? false }
        badges.onMenu = { [weak self] in self?.panelMenu() ?? NSMenu() }
        grip.onMenu = { [weak self] in self?.panelMenu() ?? NSMenu() }
        resizeHandle.resize = true; resizeHandle.onMenu = grip.onMenu
        emptyLabel.alignment = .center; emptyLabel.textColor = .secondaryLabelColor; emptyLabel.font = .systemFont(ofSize: 14)
        permissionGuide = PermissionGuideView { [weak self] in self?.showAccessibilityGuide() }
        permissionScroll.documentView = permissionGuide
        permissionScroll.drawsBackground = false; permissionScroll.hasVerticalScroller = true; permissionScroll.autohidesScrollers = true
        for view in [titleLabel, countLabel, search, attentionButton, footer, modePicker, pinButton!, settingsButton!, refreshButton!, listScroll, badgeScroll, grip, resizeHandle, emptyLabel, permissionScroll] { root.addSubview(view) }
    }

    func open() {
        if #available(macOS 14, *) { NSApp.activate() } else { NSApp.activate(ignoringOtherApps: true) }
        panel.makeKeyAndOrderFront(nil)
        if model.trusted { panel.makeFirstResponder(effectiveMode == .full ? search : badges) }
        model.refresh()
    }
    func hideAfterSwitch() {
        if !model.settings.alwaysOnTop && !model.settings.keepOpen && !(model.settings.mode == .strip && model.settings.stripLocked) { panel.orderOut(nil) }
    }
    func windowShouldClose(_ sender: NSWindow) -> Bool { sender.orderOut(nil); return false }

    func applySettings() {
        let settings = model.settings
        let mode = effectiveMode
        panel.appearance = settings.theme == .system ? nil : NSAppearance(named: settings.theme == .dark ? .darkAqua : .aqua)
        panel.level = !model.trusted || settings.alwaysOnTop || (mode == .strip && settings.stripLocked) ? .floating : .normal
        panel.collectionBehavior = settings.allSpaces ? [.canJoinAllSpaces, .fullScreenAuxiliary] : [.moveToActiveSpace, .fullScreenAuxiliary]
        pinButton.contentTintColor = settings.alwaysOnTop ? .controlAccentColor : nil
        pinButton.image = NSImage(systemSymbolName: settings.alwaysOnTop ? "pin.fill" : "pin", accessibilityDescription: L("Поверх окон"))
        modePicker.selectItem(at: DisplayMode.allCases.firstIndex(of: mode) ?? 0)
        grip.locked = settings.stripLocked; resizeHandle.locked = settings.stripLocked
        panel.invalidateCursorRects(for: grip); panel.invalidateCursorRects(for: resizeHandle)
        if previousMode != mode {
            applyingGeometry = true
            let strip = mode == .strip
            panel.styleMask = strip ? [.borderless, .nonactivatingPanel] : [.titled, .closable, .resizable, .nonactivatingPanel]
            panel.minSize = minimumSize(mode)
            panel.maxSize = mode == .strip ? NSSize(width: 10000, height: 56) : mode == .horizontal ? NSSize(width: 10000, height: 190) : NSSize(width: 10000, height: 10000)
            restorePlacement()
            previousMode = mode; applyingGeometry = false
        }
        render()
    }

    private func minimumSize(_ mode: DisplayMode) -> NSSize {
        switch mode { case .full: NSSize(width: 510, height: 370); case .vertical: NSSize(width: 280, height: 280); case .horizontal: NSSize(width: 500, height: 190); case .strip: NSSize(width: 68, height: 56) }
    }
    func setMode(_ mode: DisplayMode) {
        savePlacement()
        if mode != .full { search.stringValue = ""; onlyAttention = false }
        model.updateSettings { $0.mode = mode }
    }

    func render() {
        // Do not replace the drag source or reorder rows under a held mouse button.
        if NSEvent.pressedMouseButtons & 1 != 0 {
            deferredRender?.cancel()
            let work = DispatchWorkItem { [weak self] in self?.render() }
            deferredRender = work; DispatchQueue.main.asyncAfter(deadline: .now() + 0.15, execute: work)
            return
        }
        if previousMode != effectiveMode { applySettings(); return }
        let query = search.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        filtered = model.windows.filter { (!onlyAttention || $0.needsAttention) && (query.isEmpty || $0.searchText.localizedStandardContains(query)) }
        if !filtered.contains(where: { $0.id == selected }) { selected = filtered.first?.id }
        let top = listScroll.contentView.bounds.origin
        table.reloadData()
        if let index = filtered.firstIndex(where: { $0.id == selected }) { table.selectRowIndexes(IndexSet(integer: index), byExtendingSelection: false) }
        listScroll.contentView.scroll(to: top)
        countLabel.stringValue = "\(L("Окон")): \(model.windows.count)"
        let attentionCount = model.windows.filter(\.needsAttention).count
        attentionButton.title = onlyAttention ? L("Показать все окна") : "\(L("Требуют внимания")): \(attentionCount)"
        attentionButton.isHidden = effectiveMode != .full || (attentionCount == 0 && !onlyAttention)
        footer.stringValue = model.status; footer.toolTip = model.status
        let permission = !model.trusted
        if !permission, let previousFrame = beforePermissionGuide {
            beforePermissionGuide = nil
            if effectiveMode == .full {
                applyingGeometry = true; panel.setFrame(previousFrame, display: true); applyingGeometry = false
            }
        }
        titleLabel.stringValue = permission ? "VS Code Switcher" : L("Проекты")
        emptyLabel.stringValue = permission ? L("Разрешите управление окнами VS Code\nв разделе «Универсальный доступ».") : model.windows.isEmpty ? L("Открытых окон VS Code пока нет.\nОткройте проект в редакторе.") : onlyAttention ? L("Нет окон, требующих внимания") : L("По запросу ничего не найдено")
        emptyLabel.isHidden = permission || !filtered.isEmpty
        permissionScroll.isHidden = !permission
        panel.level = permission || model.settings.alwaysOnTop || (model.settings.mode == .strip && model.settings.stripLocked) ? .floating : .normal
        rebuildBadges()
        root.needsLayout = true
    }

    private func layoutUI() {
        let width = root.bounds.width, height = root.bounds.height
        let mode = effectiveMode, strip = mode == .strip, full = mode == .full
        for view in [titleLabel, countLabel, modePicker, pinButton!, settingsButton!, refreshButton!, footer] { view.isHidden = strip }
        search.isHidden = !full || !model.trusted
        countLabel.isHidden = strip || !model.trusted
        modePicker.isHidden = strip || !model.trusted
        pinButton.isHidden = strip || !model.trusted
        refreshButton.isHidden = strip || !model.trusted
        listScroll.isHidden = !full || !model.trusted
        badgeScroll.isHidden = full || !model.trusted
        grip.isHidden = !strip; resizeHandle.isHidden = !strip
        if strip {
            grip.frame = NSRect(x: 0, y: 0, width: 14, height: height)
            resizeHandle.frame = NSRect(x: width - 8, y: 0, width: 8, height: height)
            badgeScroll.frame = NSRect(x: 14, y: 0, width: max(0, width - 22), height: height)
            emptyLabel.font = .systemFont(ofSize: 10)
            emptyLabel.frame = NSRect(x: 14, y: 9, width: max(0, width - 22), height: height - 12)
            if filtered.isEmpty { emptyLabel.stringValue = L("Нет окон") }
        } else {
            let narrow = mode == .vertical
            titleLabel.isHidden = narrow
            titleLabel.frame = NSRect(x: 22, y: 17, width: max(0, width - (model.trusted ? 385 : 90)), height: 32)
            settingsButton.frame = NSRect(x: width - 54, y: 18, width: 32, height: 28)
            refreshButton.frame = NSRect(x: width - 92, y: 18, width: 32, height: 28)
            pinButton.frame = NSRect(x: width - 130, y: 18, width: 32, height: 28)
            pinButton.isHidden = narrow || !model.trusted
            modePicker.frame = NSRect(x: narrow ? 16 : width - 320, y: 19, width: narrow ? width - 115 : 180, height: 26)
            countLabel.frame = NSRect(x: width - 125, y: full ? 113 : 52, width: 100, height: 18)
            search.frame = NSRect(x: 22, y: 65, width: width - 44, height: 28)
            attentionButton.frame = NSRect(x: 22, y: 109, width: 250, height: 25)
            listScroll.frame = NSRect(x: 12, y: 142, width: width - 24, height: max(0, height - 177))
            badgeScroll.frame = NSRect(x: 12, y: 72, width: width - 24, height: max(0, height - 99))
            footer.frame = NSRect(x: 22, y: height - 25, width: width - 44, height: 16)
            let emptyY = max(full ? 155 : 85, height / 2 - 50)
            emptyLabel.font = .systemFont(ofSize: 14)
            emptyLabel.frame = NSRect(x: 28, y: emptyY, width: width - 56, height: 60)
            permissionScroll.frame = NSRect(x: 22, y: 58, width: max(0, width - 44), height: max(0, height - 70))
            permissionGuide.frame = NSRect(x: 0, y: 0, width: max(0, permissionScroll.contentSize.width), height: max(permissionGuide.requiredHeight(for: permissionScroll.contentSize.width), permissionScroll.contentSize.height))
        }
        if abs(lastBadgeWidth - badgeScroll.contentSize.width) > 0.5 { rebuildBadges() }
    }

    private func rebuildBadges() {
        guard effectiveMode != .full else { return }
        let width = max(1, badgeScroll.contentSize.width)
        lastBadgeWidth = width
        let horizontal = effectiveMode != .vertical
        let tiny = effectiveMode == .strip && root.bounds.width <= 120
        let origin = badgeScroll.contentView.bounds.origin
        badgeScroll.horizontal = horizontal; badgeScroll.tiny = tiny
        badgeScroll.hasHorizontalScroller = horizontal && !tiny
        badgeScroll.hasVerticalScroller = !horizontal
        badges.horizontal = horizontal
        badges.subviews.forEach { $0.removeFromSuperview() }
        var offset: CGFloat = 0
        let height: CGFloat = effectiveMode == .strip ? 48 : 46
        for info in filtered {
            let badge = BadgeView(info: info, avatar: model.settings.avatars[info.projectKey], showAvatar: model.settings.showAvatars, tiny: tiny)
            let measured = info.localizedProject.size(withAttributes: [.font: NSFont.systemFont(ofSize: 12, weight: .medium)]).width
            let itemWidth = tiny || !horizontal ? width : min(260, max(95, measured + (model.settings.showAvatars ? 65 : 38)))
            badge.frame = NSRect(x: horizontal ? offset : 0, y: horizontal ? 0 : offset, width: itemWidth, height: height)
            badge.selected = selected == info.id
            badge.onSelect = { [weak self] in self?.select(info.id) }
            badge.onActivate = { [weak self] in self?.model.activate(info.id) }
            badge.onMenu = { [weak self] in self?.projectMenu(info) ?? NSMenu() }
            badge.onDrag = { [weak self] point in self?.badges.trackBadge(at: point) }
            badge.onDrop = { [weak self] point in self?.badges.dropBadge(key: info.projectKey, at: point) }
            badges.addSubview(badge); offset += horizontal ? itemWidth : height
        }
        badges.frame = NSRect(x: 0, y: 0, width: horizontal ? max(width, offset) : width, height: horizontal ? height : max(badgeScroll.contentSize.height, offset))
        badgeScroll.contentView.scroll(to: NSPoint(x: min(origin.x, max(0, badges.frame.width - width)), y: min(origin.y, max(0, badges.frame.height - badgeScroll.contentSize.height))))
    }

    private func select(_ id: UUID) {
        selected = id
        for badge in badges.subviews.compactMap({ $0 as? BadgeView }) { badge.selected = badge.info.id == id }
    }
    func numberOfRows(in tableView: NSTableView) -> Int { filtered.count }
    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        let identifier = NSUserInterfaceItemIdentifier("ProjectRow")
        let cell = tableView.makeView(withIdentifier: identifier, owner: self) as? ProjectRow ?? ProjectRow()
        cell.identifier = identifier
        let info = filtered[row]; cell.configure(info, avatar: model.settings.avatars[info.projectKey])
        cell.onMenu = { [weak self] in self?.projectMenu(info) ?? NSMenu() }
        return cell
    }
    func tableViewSelectionDidChange(_ notification: Notification) { if filtered.indices.contains(table.selectedRow) { selected = filtered[table.selectedRow].id } }
    func tableView(_ tableView: NSTableView, pasteboardWriterForRow row: Int) -> NSPasteboardWriting? {
        guard search.stringValue.isEmpty, !onlyAttention else { return nil }
        let item = NSPasteboardItem(); item.setString(filtered[row].projectKey, forType: projectDragType); return item
    }
    func tableView(_ tableView: NSTableView, validateDrop info: NSDraggingInfo, proposedRow row: Int, proposedDropOperation dropOperation: NSTableView.DropOperation) -> NSDragOperation {
        guard search.stringValue.isEmpty, !onlyAttention, info.draggingPasteboard.string(forType: projectDragType) != nil else { return [] }
        tableView.setDropRow(row, dropOperation: .above); return .move
    }
    func tableView(_ tableView: NSTableView, acceptDrop info: NSDraggingInfo, row: Int, dropOperation: NSTableView.DropOperation) -> Bool {
        guard let key = info.draggingPasteboard.string(forType: projectDragType) else { return false }
        model.reorder(key: key, before: filtered.indices.contains(row) ? filtered[row].projectKey : nil); return true
    }
    func controlTextDidChange(_ obj: Notification) { render() }
    func control(_ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector) -> Bool {
        if [#selector(NSResponder.moveUp(_:)), #selector(NSResponder.moveDown(_:)), #selector(NSResponder.insertNewline(_:)), #selector(NSResponder.cancelOperation(_:))].contains(commandSelector), let event = NSApp.currentEvent { return handleKey(event) }
        return false
    }
    private func handleKey(_ event: NSEvent) -> Bool {
        if event.keyCode == 53 { panel.orderOut(nil); return true }
        if event.keyCode == 36 || event.keyCode == 76 { if let selected { model.activate(selected) }; return true }
        guard [123, 124, 125, 126].contains(event.keyCode), !filtered.isEmpty else { return false }
        if model.settings.mode == .full && [123, 124].contains(event.keyCode) { return false }
        let delta = event.keyCode == 123 || event.keyCode == 126 ? -1 : 1
        let index = filtered.firstIndex(where: { $0.id == selected }) ?? 0
        if event.modifierFlags.contains([.command, .option]) {
            guard search.stringValue.isEmpty, !onlyAttention else { NSSound.beep(); return true }
            var keys: [String] = []
            for key in filtered.map(\.projectKey) where !keys.contains(key) { keys.append(key) }
            let key = filtered[index].projectKey
            if let position = keys.firstIndex(of: key), keys.indices.contains(position + delta) {
                let anchorIndex = delta < 0 ? position - 1 : position + 2
                model.reorder(key: key, before: keys.indices.contains(anchorIndex) ? keys[anchorIndex] : nil)
            }
        } else {
            let next = min(max(0, index + delta), filtered.count - 1)
            select(filtered[next].id)
            table.selectRowIndexes(IndexSet(integer: next), byExtendingSelection: false); table.scrollRowToVisible(next)
            if let badge = badges.subviews.compactMap({ $0 as? BadgeView }).first(where: { $0.info.id == selected }) { badges.scrollToVisible(badge.frame) }
        }
        return true
    }

    func projectMenu(_ info: WindowInfo) -> NSMenu {
        let menu = NSMenu()
        menu.addItem(ActionMenuItem(L("Перейти к окну")) { [weak self] in self?.model.activate(info.id) })
        menu.addItem(ActionMenuItem(info.manuallyMarked ? L("Снять ручную отметку") : L("Отметить: нужен ответ")) { [weak self] in self?.model.mark(info.id) })
        menu.addItem(.separator())
        menu.addItem(ActionMenuItem(L("Изменить значок…")) { [weak self] in
            DispatchQueue.main.async { self?.editAvatar(info) }
        })
        menu.addItem(ActionMenuItem(L("Вернуть значок папки")) { [weak self] in self?.model.updateSettings { $0.avatars.removeValue(forKey: info.projectKey) } })
        if info.attention.quality != .complete && model.settings.detectAttention {
            let item = NSMenuItem(title: "\(L("Автоопределение")): \(info.attention.quality == .partial ? L("частично") : L("нет данных"))", action: nil, keyEquivalent: ""); item.isEnabled = false; menu.addItem(item)
        }
        if model.settings.mode == .strip { menu.addItem(.separator()); appendPanelCommands(menu) }
        return menu
    }
    func panelMenu() -> NSMenu { let menu = NSMenu(); appendPanelCommands(menu); return menu }
    private func appendPanelCommands(_ menu: NSMenu) {
        menu.addItem(ActionMenuItem(model.settings.stripLocked ? L("Разблокировать положение") : L("Закрепить здесь")) { [weak self] in
            guard let self else { return }; savePlacement(); model.updateSettings { $0.stripLocked.toggle() }
        })
        menu.addItem(ActionMenuItem(L("Вернуть заголовок и кнопки")) { [weak self] in self?.setMode(.horizontal) })
        menu.addItem(ActionMenuItem(L("Полный список")) { [weak self] in self?.setMode(.full) })
        menu.addItem(ActionMenuItem(L("Настройки…")) { [weak self] in self?.openSettings?() })
        menu.addItem(ActionMenuItem(L("Скрыть")) { [weak self] in self?.panel.orderOut(nil) })
    }
    private func editAvatar(_ info: WindowInfo) {
        let alert = NSAlert(); alert.messageText = "\(L("Значок проекта")): \(info.title.project)"
        alert.informativeText = L("Один emoji или до двух букв. Пустое поле вернёт значок папки.")
        let input = NSTextField(string: model.settings.avatars[info.projectKey] ?? "")
        input.frame = NSRect(x: 0, y: 0, width: 260, height: 28); alert.accessoryView = input
        alert.addButton(withTitle: L("Сохранить")); alert.addButton(withTitle: L("Отмена"))
        alert.window.initialFirstResponder = input
        if alert.runModal() == .alertFirstButtonReturn {
            let value = input.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
            guard value.count <= 2, !value.contains(where: \.isWhitespace) else { model.report(L("Используйте один emoji или до двух букв.")); return }
            model.updateSettings { $0.avatars[info.projectKey] = value.isEmpty ? nil : value }
        }
    }

    private func displayID(_ screen: NSScreen) -> String {
        guard let number = screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber,
              let uuid = CGDisplayCreateUUIDFromDisplayID(number.uint32Value)?.takeRetainedValue() else { return screen.localizedName }
        return CFUUIDCreateString(nil, uuid) as String
    }
    private func restorePlacement() {
        guard let fallback = NSScreen.screens.first(where: { $0.frame.contains(NSEvent.mouseLocation) }) ?? NSScreen.main else { return }
        let mode = effectiveMode
        let saved = model.settings.placements[mode.rawValue]
        let screen = NSScreen.screens.first(where: { displayID($0) == saved?.displayID }) ?? fallback
        let area = screen.visibleFrame
        let defaults: NSSize = switch mode {
        case .full: NSSize(width: 620, height: 680)
        case .vertical: NSSize(width: 300, height: 540)
        case .horizontal: NSSize(width: 820, height: 190)
        case .strip: NSSize(width: 680, height: 56)
        }
        let placement = (saved ?? PanelPlacement(displayID: displayID(screen), x: (area.width - defaults.width) / 2, y: (area.height - defaults.height) / 2, width: defaults.width, height: defaults.height))
            .clamped(availableWidth: area.width, availableHeight: area.height, minimumWidth: minimumSize(mode).width, minimumHeight: minimumSize(mode).height)
        panel.setFrame(NSRect(x: area.minX + placement.x, y: area.minY + placement.y, width: placement.width, height: mode == .strip ? 56 : mode == .horizontal ? 190 : placement.height), display: true)
    }
    func savePlacement() {
        guard !applyingGeometry, model.trusted, let screen = panel.screen else { return }
        let rect = panel.frame, area = screen.visibleFrame
        model.settings.placements[model.settings.mode.rawValue] = PanelPlacement(displayID: displayID(screen), x: rect.minX - area.minX, y: rect.minY - area.minY, width: rect.width, height: rect.height)
        model.save()
    }
    func windowDidMove(_ notification: Notification) { schedulePlacement() }
    func windowDidResize(_ notification: Notification) { root.needsLayout = true; schedulePlacement() }
    private func schedulePlacement() {
        guard !applyingGeometry else { return }
        placementWork?.cancel()
        let work = DispatchWorkItem { [weak self] in self?.savePlacement() }
        placementWork = work; DispatchQueue.main.asyncAfter(deadline: .now() + 0.4, execute: work)
    }
    @objc private func screenChanged() { applyingGeometry = true; restorePlacement(); applyingGeometry = false }
    @objc private func rowClicked() { if filtered.indices.contains(table.clickedRow) { model.activate(filtered[table.clickedRow].id) } }
    @objc private func toggleAttention() { onlyAttention.toggle(); render() }
    @objc private func togglePin() { model.updateSettings { $0.alwaysOnTop.toggle() } }
    @objc private func settingsClicked() { openSettings?() }
    @objc private func refreshClicked() { model.refresh() }
    @objc private func modeSelectionChanged() { if let raw = modePicker.selectedItem?.representedObject as? String, let mode = DisplayMode(rawValue: raw) { setMode(mode) } }
    private func showAccessibilityGuide() {
        guard !model.demo else { return }
        beforePermissionGuide = beforePermissionGuide ?? panel.frame
        if let screen = panel.screen ?? NSScreen.main {
            let area = screen.visibleFrame
            applyingGeometry = true
            panel.setFrameOrigin(NSPoint(x: area.minX + 12, y: min(max(panel.frame.minY, area.minY), area.maxY - panel.frame.height)))
            applyingGeometry = false
        }
        model.openAccessibilitySettings()
    }
}
