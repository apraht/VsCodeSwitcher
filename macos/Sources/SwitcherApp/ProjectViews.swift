import AppKit
import SwitcherCore

extension WindowInfo {
    var localizedProject: String {
        let emptyTitles = ["", "Visual Studio Code", "Visual Studio Code - Insiders", "Visual Studio Code — Insiders", "VSCodium", "Code - Insiders"]
        return emptyTitles.contains(rawTitle.trimmingCharacters(in: .whitespacesAndNewlines)) ? L("Без проекта") : title.project
    }
    var localizedSubtitle: String {
        if localizedProject != title.project && title.subtitle == "Пустое окно" { return L("Пустое окно") }
        return title.subtitle == "Нет открытой вкладки" ? L("Нет открытой вкладки") : title.subtitle
    }
}

let projectDragType = NSPasteboard.PasteboardType("app.vscodeswitcher.project")

@MainActor
func symbolButton(_ name: String, help: String, target: AnyObject, action: Selector) -> NSButton {
    let button = NSButton(image: NSImage(systemSymbolName: name, accessibilityDescription: help) ?? NSImage(), target: target, action: action)
    button.bezelStyle = .texturedRounded
    button.toolTip = help
    button.setAccessibilityLabel(help)
    return button
}

@MainActor
final class AvatarView: NSView {
    var text: String? { didSet { needsDisplay = true } }
    override func draw(_ dirtyRect: NSRect) {
        let circle = bounds.insetBy(dx: 1, dy: 1)
        NSColor.controlBackgroundColor.setFill(); NSBezierPath(ovalIn: circle).fill()
        NSColor.separatorColor.setStroke(); NSBezierPath(ovalIn: circle).stroke()
        if let text, !text.isEmpty {
            let attributes: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: bounds.height * (text.count == 1 ? 0.58 : 0.34), weight: .medium), .foregroundColor: NSColor.labelColor]
            let size = text.size(withAttributes: attributes)
            text.draw(at: NSPoint(x: (bounds.width - size.width) / 2, y: (bounds.height - size.height) / 2), withAttributes: attributes)
        } else if let icon = NSImage(systemSymbolName: "folder", accessibilityDescription: nil)?.withSymbolConfiguration(.init(paletteColors: [.labelColor])) {
            icon.draw(in: bounds.insetBy(dx: 8, dy: 8))
        }
    }
}

@MainActor
final class AttentionDot: NSView {
    var kind: AttentionKind = .none { didSet { needsDisplay = true; isHidden = kind == .none } }
    override func draw(_ dirtyRect: NSRect) {
        let color: NSColor = kind == .question ? .systemBlue : .systemYellow
        color.withAlphaComponent(0.18).setFill(); NSBezierPath(ovalIn: bounds).fill()
        color.setFill(); NSBezierPath(ovalIn: bounds.insetBy(dx: 3, dy: 3)).fill()
    }
}

@MainActor
final class ProjectRow: NSTableCellView {
    let avatar = AvatarView()
    let heading = NSTextField(labelWithString: "")
    let subtitle = NSTextField(labelWithString: "")
    let dot = AttentionDot()
    let more = NSButton(title: "⋯", target: nil, action: nil)
    var onMenu: (() -> NSMenu)?
    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        heading.font = .systemFont(ofSize: 13, weight: .semibold)
        subtitle.font = .systemFont(ofSize: 11); subtitle.textColor = .secondaryLabelColor
        for label in [heading, subtitle] { label.lineBreakMode = .byTruncatingTail; label.maximumNumberOfLines = 1 }
        more.bezelStyle = .inline; more.font = .systemFont(ofSize: 18)
        more.target = self; more.action = #selector(openMenu)
        more.setAccessibilityLabel(L("Действия с проектом"))
        for view in [avatar, heading, subtitle, dot, more] { addSubview(view) }
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    override func layout() {
        super.layout()
        avatar.frame = NSRect(x: 12, y: 14, width: 34, height: 34)
        heading.frame = NSRect(x: 58, y: 32, width: max(0, bounds.width - 125), height: 20)
        subtitle.frame = NSRect(x: 58, y: 12, width: max(0, bounds.width - 125), height: 18)
        dot.frame = NSRect(x: bounds.width - 54, y: 25, width: 13, height: 13)
        more.frame = NSRect(x: bounds.width - 32, y: 20, width: 26, height: 25)
    }
    func configure(_ info: WindowInfo, avatar text: String?) {
        heading.stringValue = info.localizedProject
        subtitle.stringValue = info.localizedSubtitle + (info.title.remote.isEmpty ? "" : " · " + info.title.remote)
        avatar.text = text
        dot.kind = info.manuallyMarked ? .question : info.attention.kind
        dot.toolTip = info.manuallyMarked ? L("Отмечено вручную") : info.attention.kind == .question ? L("Ожидается ответ") : L("Ответ завершён или не прочитан")
        toolTip = info.rawTitle + (info.attention.quality == .partial ? L("\nАвтоматическая проверка выполнена частично") : "")
        setAccessibilityLabel(info.localizedProject + ", " + subtitle.stringValue)
    }
    @objc private func openMenu() { if let menu = onMenu?() { menu.popUp(positioning: nil, at: NSPoint(x: 0, y: more.bounds.maxY), in: more) } }
}

@MainActor
final class WindowTable: NSTableView {
    var onKey: ((NSEvent) -> Bool)?
    var menuForRow: ((Int) -> NSMenu?)?
    override func keyDown(with event: NSEvent) { if onKey?(event) != true { super.keyDown(with: event) } }
    override func menu(for event: NSEvent) -> NSMenu? { menuForRow?(row(at: convert(event.locationInWindow, from: nil))) }
}

@MainActor
final class BadgeView: NSView {
    var info: WindowInfo
    var avatarText: String?
    var showAvatar: Bool
    var tiny: Bool
    var selected = false { didSet { needsDisplay = true } }
    var onSelect: (() -> Void)?
    var onActivate: (() -> Void)?
    var onMenu: (() -> NSMenu)?
    var onDrag: ((NSPoint) -> Void)?
    var onDrop: ((NSPoint) -> Void)?
    var canDrag = true
    private var start = NSPoint.zero
    private var dragging = false
    init(info: WindowInfo, avatar: String?, showAvatar: Bool, tiny: Bool) {
        self.info = info; self.avatarText = avatar; self.showAvatar = showAvatar; self.tiny = tiny
        super.init(frame: .zero)
        toolTip = info.localizedProject + "\n" + info.localizedSubtitle + (info.title.remote.isEmpty ? "" : " · " + info.title.remote)
        setAccessibilityElement(true); setAccessibilityRole(.button)
        setAccessibilityLabel(info.localizedProject + (info.needsAttention ? L(", требует внимания") : ""))
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    override var acceptsFirstResponder: Bool { true }
    override func accessibilityPerformPress() -> Bool { onSelect?(); onActivate?(); return true }
    override func draw(_ dirtyRect: NSRect) {
        let pill = bounds.insetBy(dx: 4, dy: 6)
        (selected ? NSColor.selectedContentBackgroundColor : NSColor.controlBackgroundColor).setFill()
        NSBezierPath(roundedRect: pill, xRadius: 17, yRadius: 17).fill()
        NSColor.separatorColor.setStroke(); NSBezierPath(roundedRect: pill, xRadius: 17, yRadius: 17).stroke()
        let textColor: NSColor = selected ? .alternateSelectedControlTextColor : .labelColor
        var leading: CGFloat = 14
        if showAvatar || tiny {
            let text = avatarText ?? (tiny && !showAvatar ? String(info.localizedProject.prefix(2)).uppercased() : "")
            if text.isEmpty {
                NSImage(systemSymbolName: "folder", accessibilityDescription: nil)?.withSymbolConfiguration(.init(paletteColors: [textColor]))?.draw(in: NSRect(x: 12, y: (bounds.height - 20) / 2, width: 20, height: 20))
            } else {
                let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: text.count == 1 ? 21 : 12, weight: .medium), .foregroundColor: textColor]
                let size = text.size(withAttributes: attrs)
                text.draw(at: NSPoint(x: 22 - size.width / 2, y: (bounds.height - size.height) / 2), withAttributes: attrs)
            }
            leading = 40
        }
        if !tiny {
            let paragraph = NSMutableParagraphStyle(); paragraph.lineBreakMode = .byTruncatingTail
            let textRight = pill.maxX - (info.needsAttention ? 29 : 12)
            info.localizedProject.draw(in: NSRect(x: leading, y: (bounds.height - 17) / 2, width: max(0, textRight - leading), height: 18), withAttributes: [.font: NSFont.systemFont(ofSize: 12, weight: .medium), .foregroundColor: textColor, .paragraphStyle: paragraph])
        }
        if info.needsAttention {
            let color: NSColor = info.manuallyMarked || info.attention.kind == .question ? .systemBlue : .systemYellow
            let dot = NSRect(x: pill.maxX - (tiny ? 13 : 19), y: tiny ? pill.maxY - 13 : pill.midY - 4, width: 8, height: 8)
            (selected ? NSColor.white : color.withAlphaComponent(0.16)).setFill()
            NSBezierPath(ovalIn: dot.insetBy(dx: -2, dy: -2)).fill()
            color.setFill(); NSBezierPath(ovalIn: dot).fill()
        }
    }
    override func mouseDown(with event: NSEvent) {
        start = convert(event.locationInWindow, from: nil); dragging = false
        window?.makeFirstResponder(superview); onSelect?()
    }
    override func mouseDragged(with event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        guard canDrag, dragging || hypot(point.x - start.x, point.y - start.y) > 5 else { return }
        dragging = true
        alphaValue = 0.55
        onDrag?(event.locationInWindow)
    }
    override func mouseUp(with event: NSEvent) {
        alphaValue = 1
        if dragging { onDrop?(event.locationInWindow) }
        else if bounds.contains(convert(event.locationInWindow, from: nil)) { onActivate?() }
        dragging = false
    }
    override func menu(for event: NSEvent) -> NSMenu? { onMenu?() }
}

@MainActor
final class BadgeDocument: NSView {
    var horizontal = true
    var onDrop: ((String, String?) -> Void)?
    var onKey: ((NSEvent) -> Bool)?
    var onMenu: (() -> NSMenu)?
    var insertion: CGFloat? { didSet { needsDisplay = true } }
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override init(frame frameRect: NSRect) { super.init(frame: frameRect); registerForDraggedTypes([projectDragType]) }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    override func keyDown(with event: NSEvent) { if onKey?(event) != true { super.keyDown(with: event) } }
    override func menu(for event: NSEvent) -> NSMenu? { onMenu?() }
    func trackBadge(at windowPoint: NSPoint) {
        let point = convert(windowPoint, from: nil)
        let items = subviews.compactMap { $0 as? BadgeView }
        let anchor = items.first { horizontal ? point.x < $0.frame.midX : point.y < $0.frame.midY }
        insertion = anchor.map { horizontal ? $0.frame.minX : $0.frame.minY }
            ?? items.last.map { horizontal ? $0.frame.maxX : $0.frame.maxY } ?? 0
        scrollToVisible(NSRect(x: point.x - 10, y: point.y - 10, width: 20, height: 20))
    }
    func dropBadge(key: String, at windowPoint: NSPoint) {
        defer { insertion = nil }
        let point = convert(windowPoint, from: nil)
        guard visibleRect.insetBy(dx: -12, dy: -12).contains(point) else { return }
        let anchor = subviews.compactMap { $0 as? BadgeView }.first { horizontal ? point.x < $0.frame.midX : point.y < $0.frame.midY }
        onDrop?(key, anchor?.info.projectKey)
    }
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation { draggingUpdated(sender) }
    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        guard sender.draggingPasteboard.string(forType: projectDragType) != nil else { return [] }
        let point = convert(sender.draggingLocation, from: nil)
        let badges = subviews.compactMap { $0 as? BadgeView }
        let anchor = badges.first { horizontal ? point.x < $0.frame.midX : point.y < $0.frame.midY }
        insertion = anchor.map { horizontal ? $0.frame.minX : $0.frame.minY } ?? badges.last.map { horizontal ? $0.frame.maxX : $0.frame.maxY } ?? 0
        if let event = NSApp.currentEvent { _ = autoscroll(with: event) }
        return .move
    }
    override func draggingExited(_ sender: NSDraggingInfo?) { insertion = nil }
    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool { sender.draggingPasteboard.string(forType: projectDragType) != nil }
    override func concludeDragOperation(_ sender: NSDraggingInfo?) { insertion = nil }
    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        defer { insertion = nil }
        guard let key = sender.draggingPasteboard.string(forType: projectDragType) else { return false }
        let point = convert(sender.draggingLocation, from: nil)
        let anchor = subviews.compactMap { $0 as? BadgeView }.first { horizontal ? point.x < $0.frame.midX : point.y < $0.frame.midY }
        onDrop?(key, anchor?.info.projectKey); return true
    }
    override func draw(_ dirtyRect: NSRect) {
        guard let insertion else { return }
        NSColor.controlAccentColor.setFill()
        (horizontal ? NSRect(x: insertion, y: 5, width: 2, height: bounds.height - 10) : NSRect(x: 5, y: insertion, width: bounds.width - 10, height: 2)).fill()
    }
}

@MainActor
final class BadgeScrollView: NSScrollView {
    var horizontal = false
    var tiny = false
    private var wheelAccumulation: CGFloat = 0
    override func scrollWheel(with event: NSEvent) {
        guard horizontal, let documentView else { super.scrollWheel(with: event); return }
        let delta = abs(event.scrollingDeltaX) > abs(event.scrollingDeltaY) ? event.scrollingDeltaX : event.scrollingDeltaY
        var x = contentView.bounds.minX
        if tiny {
            wheelAccumulation += delta
            if abs(wheelAccumulation) >= (event.hasPreciseScrollingDeltas ? 15 : 1) {
                x += wheelAccumulation > 0 ? -contentSize.width : contentSize.width
                wheelAccumulation = 0
                x = (x / max(1, contentSize.width)).rounded() * contentSize.width
            }
        } else { x -= delta * (event.hasPreciseScrollingDeltas ? 1 : 12) }
        contentView.scroll(to: NSPoint(x: min(max(x, 0), max(0, documentView.bounds.width - contentSize.width)), y: 0))
        reflectScrolledClipView(contentView)
    }
}
