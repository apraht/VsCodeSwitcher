import Foundation

public enum DisplayMode: String, Codable, CaseIterable, Sendable {
    case full, vertical, horizontal, strip
    public var title: String {
        switch self { case .full: L("Полный список"); case .vertical: L("Вертикальная панель"); case .horizontal: L("Горизонтальная панель"); case .strip: L("Лента без заголовка") }
    }
}
public enum ThemeChoice: String, Codable, CaseIterable, Sendable { case system, light, dark }

public struct PanelPlacement: Codable, Equatable, Sendable {
    public var displayID: String
    public var x: Double
    public var y: Double
    public var width: Double
    public var height: Double
    public init(displayID: String, x: Double, y: Double, width: Double, height: Double) {
        self.displayID = displayID; self.x = x; self.y = y; self.width = width; self.height = height
    }
    public func clamped(availableWidth: Double, availableHeight: Double, minimumWidth: Double, minimumHeight: Double) -> PanelPlacement {
        var copy = self
        copy.width = min(max(width.isFinite ? width : minimumWidth, minimumWidth), availableWidth)
        copy.height = min(max(height.isFinite ? height : minimumHeight, minimumHeight), availableHeight)
        copy.x = min(max(x.isFinite ? x : 0, 0), max(0, availableWidth - copy.width))
        copy.y = min(max(y.isFinite ? y : 0, 0), max(0, availableHeight - copy.height))
        return copy
    }
}

public struct Settings: Codable, Sendable {
    public var version = 1
    public var mode: DisplayMode = .vertical
    public var theme: ThemeChoice = .system
    public var language: String = "system"
    public var alwaysOnTop = false
    public var keepOpen = false
    public var allSpaces = true
    public var showAvatars = true
    public var detectAttention = true
    public var stripLocked = false
    public var hotKeyCode: UInt32 = 13 // ANSI W; same physical key in Cyrillic layouts.
    public var hotKeyModifiers: UInt32 = 6144 // controlKey | optionKey
    public var hotKeyLabel = "⌃⌥W"
    public var projectOrder: [String] = []
    public var avatars: [String: String] = [:]
    public var placements: [String: PanelPlacement] = [:]
    public init() {}
}

public enum SettingsPersistence {
    public static func load(from url: URL) throws -> Settings {
        guard FileManager.default.fileExists(atPath: url.path) else { return Settings() }
        let data = try Data(contentsOf: url)
        // Merge missing keys with defaults so adding a setting doesn't invalidate older files.
        let defaults = try JSONSerialization.jsonObject(with: JSONEncoder().encode(Settings())) as! [String: Any]
        guard let stored = try JSONSerialization.jsonObject(with: data) as? [String: Any] else { throw CocoaError(.coderReadCorrupt) }
        if let version = stored["version"] as? Int, version > 1 { throw CocoaError(.coderReadCorrupt) }
        let merged = defaults.merging(stored) { _, new in new }
        return try JSONDecoder().decode(Settings.self, from: JSONSerialization.data(withJSONObject: merged))
    }
    public static func save(_ settings: Settings, to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        let encoder = JSONEncoder(); encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        try encoder.encode(settings).write(to: url, options: .atomic)
    }
}
