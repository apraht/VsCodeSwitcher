import AppKit
import SwitcherCore

/// A file-promise-free drag of the actual running .app bundle into System Settings.
@MainActor
final class PermissionAppIcon: NSView, NSDraggingSource {
    private var applicationURL: URL? {
        let url = Bundle.main.bundleURL
        return url.pathExtension.lowercased() == "app" ? url : nil
    }
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        setAccessibilityElement(true)
        setAccessibilityRole(.button)
        setAccessibilityLabel(L("Перетащите значок в список или нажмите «+», выберите приложение и включите доступ."))
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .openHand) }
    override func accessibilityPerformPress() -> Bool { reveal(); return true }
    func reveal() {
        guard let applicationURL else { return }
        NSWorkspace.shared.activateFileViewerSelecting([applicationURL])
    }
    override func mouseDown(with event: NSEvent) {
        guard let applicationURL else { NSSound.beep(); return }
        let icon = NSWorkspace.shared.icon(forFile: applicationURL.path)
        let item = NSDraggingItem(pasteboardWriter: applicationURL as NSURL)
        item.setDraggingFrame(NSRect(x: 12, y: 8, width: 56, height: 56), contents: icon)
        beginDraggingSession(with: [item], event: event, source: self)
    }
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation { .copy }
    override func draw(_ dirtyRect: NSRect) {
        NSColor.controlAccentColor.withAlphaComponent(0.09).setFill()
        let box = NSBezierPath(roundedRect: bounds.insetBy(dx: 1, dy: 1), xRadius: 14, yRadius: 14)
        box.fill()
        NSColor.controlAccentColor.withAlphaComponent(0.42).setStroke()
        box.lineWidth = 1
        box.setLineDash([4, 3], count: 2, phase: 0)
        box.stroke()
        let icon = applicationURL.map { NSWorkspace.shared.icon(forFile: $0.path) } ?? NSApp.applicationIconImage
        icon?.draw(in: NSRect(x: 12, y: 8, width: 56, height: 56))
        let text = "VS Code Switcher"
        let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 13, weight: .semibold), .foregroundColor: NSColor.labelColor]
        text.draw(in: NSRect(x: 78, y: 25, width: max(0, bounds.width - 120), height: 22), withAttributes: attrs)
        NSImage(systemSymbolName: "arrow.up.right", accessibilityDescription: nil)?.draw(in: NSRect(x: bounds.width - 30, y: 26, width: 16, height: 16))
    }
}

@MainActor
final class PermissionGuideView: NSView {
    private let heading = NSTextField(wrappingLabelWithString: L("Разрешите управление окнами VS Code\nв разделе «Универсальный доступ»."))
    private let instruction = NSTextField(wrappingLabelWithString: L("Перетащите значок в список или нажмите «+», выберите приложение и включите доступ."))
    private let repair = NSTextField(wrappingLabelWithString: L("Если доступ уже включён, удалите старую запись кнопкой «−» и добавьте приложение заново."))
    private let first = NSTextField(labelWithString: "1")
    private let second = NSTextField(labelWithString: "2")
    private let openSettings = ActionButton(L("Открыть системные настройки")) {}
    private let application = PermissionAppIcon()
    private let finder = ActionButton("Finder ↗") {}
    override var isFlipped: Bool { true }
    init(onOpenSettings: @escaping () -> Void) {
        super.init(frame: NSRect(x: 0, y: 0, width: 460, height: 370))
        heading.font = .systemFont(ofSize: 18, weight: .semibold)
        heading.textColor = .labelColor
        instruction.font = .systemFont(ofSize: 13)
        instruction.textColor = .secondaryLabelColor
        repair.font = .systemFont(ofSize: 11)
        repair.textColor = .secondaryLabelColor
        for number in [first, second] {
            number.font = .systemFont(ofSize: 13, weight: .bold)
            number.textColor = .controlAccentColor
            number.alignment = .center
        }
        openSettings.bezelStyle = .rounded
        openSettings.keyEquivalent = ""
        self.openSettings.handler = onOpenSettings
        finder.bezelStyle = .inline
        finder.handler = { [weak application] in application?.reveal() }
        for view in [heading, instruction, repair, first, second, openSettings, application, finder] { addSubview(view) }
    }
    required init?(coder: NSCoder) { fatalError("init(coder:) has not been implemented") }
    private func textHeight(_ field: NSTextField, width: CGFloat, minimum: CGFloat) -> CGFloat {
        let rect = (field.stringValue as NSString).boundingRect(
            with: NSSize(width: max(1, width), height: 2_000),
            options: [.usesLineFragmentOrigin, .usesFontLeading],
            attributes: [.font: field.font ?? NSFont.systemFont(ofSize: 13)]
        )
        return max(minimum, ceil(rect.height) + 4)
    }
    func requiredHeight(for width: CGFloat) -> CGFloat {
        let body = max(1, width - 55)
        return 8 + textHeight(heading, width: width - 16, minimum: 55) + 13 + 32 + 20
            + textHeight(instruction, width: body, minimum: 60) + 8 + 74 + 10 + 25 + 9
            + textHeight(repair, width: body, minimum: 48) + 12
    }
    override func layout() {
        super.layout()
        let w = bounds.width, body = max(0, w - 55)
        let headingHeight = textHeight(heading, width: w - 16, minimum: 55)
        let instructionHeight = textHeight(instruction, width: body, minimum: 60)
        let repairHeight = textHeight(repair, width: body, minimum: 48)
        var y: CGFloat = 8
        heading.frame = NSRect(x: 8, y: y, width: max(0, w - 16), height: headingHeight)
        y += headingHeight + 13
        first.frame = NSRect(x: 8, y: y + 4, width: 26, height: 25)
        openSettings.frame = NSRect(x: 44, y: y, width: min(max(240, openSettings.fittingSize.width + 20), body), height: 32)
        y += 52
        second.frame = NSRect(x: 8, y: y + 3, width: 26, height: 25)
        instruction.frame = NSRect(x: 44, y: y, width: body, height: instructionHeight)
        y += instructionHeight + 8
        application.frame = NSRect(x: 44, y: y, width: body, height: 74)
        y += 84
        finder.frame = NSRect(x: 44, y: y, width: 100, height: 25)
        y += 34
        repair.frame = NSRect(x: 44, y: y, width: body, height: repairHeight)
    }
}
