import AppKit
import ApplicationServices
import SwitcherCore

struct EditorProcess: Sendable {
    let pid: Int32
    let bundleID: String
    let generation: TimeInterval
    let active: Bool
}

struct WindowSnapshot: Sendable {
    var windows: [WindowInfo]
    var failures: Int
}

/// All foreign AX references are confined to this actor. UI receives value snapshots only.
actor WindowService {
    private struct Entry {
        var element: AXUIElement
        var info: WindowInfo
        var generation: TimeInterval
    }
    private var entries: [UUID: Entry] = [:]
    private var stableOrder: [UUID] = []
    private var enabledAccessibility: Set<String> = []
    private var attentionCursor = 0

    func refresh(processes: [EditorProcess], detectAttention: Bool) -> WindowSnapshot {
        AXUIElementSetMessagingTimeout(AXUIElementCreateSystemWide(), 0.08)
        var next: [UUID: Entry] = [:]
        var discovered: [UUID] = []
        var failures = 0
        for process in processes {
            let app = AXUIElementCreateApplication(process.pid)
            let generationKey = "\(process.pid):\(process.generation)"
            if detectAttention && !enabledAccessibility.contains(generationKey) {
                // Electron's documented opt-in; does not change VS Code user settings.
                if AXUIElementSetAttributeValue(app, "AXManualAccessibility" as CFString, kCFBooleanTrue) == .success {
                    enabledAccessibility.insert(generationKey)
                }
            }
            var windowsValue: CFTypeRef?
            let status = AXUIElementCopyAttributeValue(app, kAXWindowsAttribute as CFString, &windowsValue)
            guard status == .success, let elements = windowsValue as? [AXUIElement] else {
                failures += 1
                // A timed-out process is not evidence that its windows closed.
                for (id, var entry) in entries where entry.info.pid == process.pid && entry.generation == process.generation {
                    entry.info.attention.apply(AttentionObservation())
                    next[id] = entry; discovered.append(id)
                }
                continue
            }
            let focused = value(app, kAXFocusedWindowAttribute)
            for element in elements {
                let subrole = string(element, kAXSubroleAttribute)
                guard subrole != kAXDialogSubrole, subrole != kAXSystemDialogSubrole else { continue }
                let raw = string(element, kAXTitleAttribute)
                let previous = entries.first { _, entry in
                    entry.info.pid == process.pid && entry.generation == process.generation && CFEqual(entry.element, element)
                }
                let id = previous?.key ?? UUID()
                var info = previous?.value.info ?? WindowInfo(id: id, pid: process.pid, bundleID: process.bundleID, rawTitle: raw)
                info.rawTitle = raw; info.title = TitleParser.parse(raw)
                info.isFocused = process.active && focused.map { CFEqual($0, element) } == true
                info.isMinimized = value(element, kAXMinimizedAttribute) as? Bool ?? false
                if info.isFocused { info.attention.acknowledge() }
                if !detectAttention { info.attention = AttentionState() }
                next[id] = Entry(element: element, info: info, generation: process.generation)
                discovered.append(id)
            }
        }
        enabledAccessibility = enabledAccessibility.intersection(Set(processes.map { "\($0.pid):\($0.generation)" }))
        stableOrder = stableOrder.filter { next[$0] != nil }
        for id in discovered where !stableOrder.contains(id) { stableOrder.append(id) }
        entries = next
        return WindowSnapshot(windows: stableOrder.compactMap { entries[$0]?.info }, failures: failures)
    }

    /// Bounded round-robin work lets discovery and activation run between scans.
    func scanNext() -> WindowInfo? {
        guard !stableOrder.isEmpty else { return nil }
        attentionCursor %= stableOrder.count
        let id = stableOrder[attentionCursor]
        attentionCursor += 1
        guard var entry = entries[id] else { return nil }
        let observation = observe(entry.element)
        entry.info.attention.apply(observation, focused: entry.info.isFocused)
        entries[id] = entry
        return entry.info
    }

    func prepareActivation(_ id: UUID) -> Int32? {
        guard let entry = entries[id], value(entry.element, kAXRoleAttribute) != nil else { return nil }
        if value(entry.element, kAXMinimizedAttribute) as? Bool == true {
            guard AXUIElementSetAttributeValue(entry.element, kAXMinimizedAttribute as CFString, kCFBooleanFalse) == .success else { return nil }
        }
        _ = AXUIElementSetAttributeValue(entry.element, kAXMainAttribute as CFString, kCFBooleanTrue)
        _ = AXUIElementPerformAction(entry.element, kAXRaiseAction as CFString)
        return entry.info.pid
    }

    func raiseAndCheck(_ id: UUID) -> Bool {
        guard let entry = entries[id] else { return false }
        _ = AXUIElementPerformAction(entry.element, kAXRaiseAction as CFString)
        let app = AXUIElementCreateApplication(entry.info.pid)
        if let focused = value(app, kAXFocusedWindowAttribute), CFGetTypeID(focused) == AXUIElementGetTypeID() {
            return CFEqual(focused, entry.element)
        }
        return false
    }

    func acknowledge(_ id: UUID) { entries[id]?.info.attention.acknowledge() }

    private func observe(_ window: AXUIElement) -> AttentionObservation {
        let deadline = Date().addingTimeInterval(0.16)
        var stack = [window]
        var visited: [CFHashCode: [AXUIElement]] = [:]
        var buttons: [String] = []
        var labels: [String] = []
        var count = 0
        var failed = false
        var dialog = false
        while let element = stack.popLast() {
            if count >= 800 || Date() >= deadline {
                return AttentionClassifier.classify(buttons: buttons, labels: labels, dialog: dialog, quality: .partial)
            }
            // AX trees should be acyclic. Defensive guard for malformed providers.
            let hash = CFHash(element)
            guard !(visited[hash] ?? []).contains(where: { CFEqual($0, element) }) else { continue }
            visited[hash, default: []].append(element)
            count += 1
            let attributes = [kAXRoleAttribute, kAXTitleAttribute, kAXDescriptionAttribute] as CFArray
            var output: CFArray?
            guard AXUIElementCopyMultipleAttributeValues(element, attributes, [], &output) == .success,
                  let values = output as? [Any], values.count == 3 else { failed = true; continue }
            let role = values[0] as? String ?? ""
            if role == kAXSheetRole { dialog = true }
            let names = values.dropFirst().compactMap { $0 as? String }.filter { !$0.isEmpty && $0.count <= 200 }
            if role == kAXButtonRole { buttons.append(contentsOf: names) }
            if role == kAXStaticTextRole || role == kAXButtonRole || role == kAXGroupRole { labels.append(contentsOf: names) }
            // Never read source text, terminal buffers, or text input values.
            if [kAXTextAreaRole, kAXTextFieldRole].contains(role) { continue }
            if role == kAXStaticTextRole {
                if let text = value(element, kAXValueAttribute) as? String, text.count <= 120,
                   text == "Unread" || text.hasSuffix("— awaiting input") { labels.append(text) }
                continue
            }
            if let children = value(element, kAXChildrenAttribute) as? [AXUIElement] {
                stack.append(contentsOf: children.reversed())
            }
        }
        return AttentionClassifier.classify(buttons: buttons, labels: labels, dialog: dialog, quality: failed ? .partial : .complete)
    }

    private func value(_ element: AXUIElement, _ attribute: String) -> CFTypeRef? {
        var output: CFTypeRef?
        return AXUIElementCopyAttributeValue(element, attribute as CFString, &output) == .success ? output : nil
    }
    private func string(_ element: AXUIElement, _ attribute: String) -> String { value(element, attribute) as? String ?? "" }
}

@MainActor
final class AccessibilityEvents {
    private var observers: [Int32: AXObserver] = [:]
    var onChange: (() -> Void)?
    func sync(_ processes: [EditorProcess]) {
        let pids = Set(processes.map(\.pid))
        for pid in Array(observers.keys) where !pids.contains(pid) {
            if let observer = observers.removeValue(forKey: pid) {
                CFRunLoopRemoveSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(observer), .commonModes)
            }
        }
        for pid in pids where observers[pid] == nil {
            var observer: AXObserver?
            let callback: AXObserverCallback = { _, _, _, context in
                guard let context else { return }
                // Registered on the main run loop; no AX objects escape into UI models.
                MainActor.assumeIsolated {
                    Unmanaged<AccessibilityEvents>.fromOpaque(context).takeUnretainedValue().onChange?()
                }
            }
            guard AXObserverCreate(pid, callback, &observer) == .success, let observer else { continue }
            let app = AXUIElementCreateApplication(pid)
            AXUIElementSetMessagingTimeout(app, 0.05)
            for notification in [kAXWindowCreatedNotification, kAXFocusedWindowChangedNotification, kAXMainWindowChangedNotification] {
                _ = AXObserverAddNotification(observer, app, notification as CFString, Unmanaged.passUnretained(self).toOpaque())
            }
            CFRunLoopAddSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(observer), .commonModes)
            observers[pid] = observer
        }
    }
    func stop() {
        for observer in observers.values { CFRunLoopRemoveSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(observer), .commonModes) }
        observers.removeAll()
    }
}
