import Foundation

public struct WindowInfo: Identifiable, Equatable, Sendable {
    public let id: UUID
    public let pid: Int32
    public let bundleID: String
    public var rawTitle: String
    public var title: ParsedTitle
    public var attention = AttentionState()
    public var isFocused = false
    public var isMinimized = false
    public var manuallyMarked = false
    public var projectKey: String { bundleID + "|" + title.project + "|" + title.remote }
    public var needsAttention: Bool { manuallyMarked || attention.kind != .none }
    public var searchText: String { title.project + " " + title.subtitle + " " + title.remote + " " + rawTitle }

    public init(id: UUID = UUID(), pid: Int32, bundleID: String, rawTitle: String) {
        self.id = id; self.pid = pid; self.bundleID = bundleID; self.rawTitle = rawTitle
        self.title = TitleParser.parse(rawTitle)
    }
}

public struct ParsedTitle: Equatable, Sendable {
    public var project: String
    public var subtitle: String
    public var remote: String
    public var isAmbiguous: Bool
    public init(project: String, subtitle: String, remote: String = "", isAmbiguous: Bool = false) {
        self.project = project; self.subtitle = subtitle; self.remote = remote; self.isAmbiguous = isAmbiguous
    }
}

public enum TitleParser {
    public static func parse(_ raw: String) -> ParsedTitle {
        var text = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        let appNames = ["Visual Studio Code - Insiders", "Visual Studio Code — Insiders", "Visual Studio Code", "VSCodium", "Code - Insiders"]
        if text.isEmpty || appNames.contains(text) {
            return ParsedTitle(project: "Без проекта", subtitle: "Пустое окно")
        }
        for name in appNames {
            for separator in [" — ", " - "] where text.hasSuffix(separator + name) {
                text.removeLast((separator + name).count)
            }
        }
        if text.hasPrefix("● ") { text.removeFirst(2) }
        let separator = text.contains(" — ") ? " — " : " - "
        let parts = text.components(separatedBy: separator).map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        guard !parts.isEmpty else { return ParsedTitle(project: "Без проекта", subtitle: raw, isAmbiguous: true) }
        let index = parts.firstIndex(where: { !splitRemote($0).1.isEmpty }) ?? (parts.count > 1 ? 1 : 0)
        let (project, remote) = splitRemote(parts[index])
        let rest = parts.enumerated().filter { $0.offset != index }.map(\.element)
        return ParsedTitle(project: project, subtitle: rest.isEmpty ? "Нет открытой вкладки" : rest.joined(separator: " · "), remote: remote, isAmbiguous: parts.count > 3)
    }

    private static func splitRemote(_ text: String) -> (String, String) {
        guard text.hasSuffix("]") else { return (text, "") }
        for prefix in [" [SSH:", " [WSL:", " [Dev Container:", " [Codespaces:"] {
            if let range = text.range(of: prefix, options: [.caseInsensitive, .backwards]) {
                let name = String(text[..<range.lowerBound])
                guard !name.isEmpty else { break }
                return (name, String(text[text.index(range.lowerBound, offsetBy: 2)..<text.index(before: text.endIndex)]))
            }
        }
        return (text, "")
    }
}

public enum ProjectOrdering {
    public static func sorted(_ windows: [WindowInfo], order: [String]) -> [WindowInfo] {
        let positions = Dictionary(order.enumerated().map { ($0.element, $0.offset) }, uniquingKeysWith: min)
        return windows.enumerated().sorted {
            let lhs = positions[$0.element.projectKey, default: Int.max]
            let rhs = positions[$1.element.projectKey, default: Int.max]
            return lhs == rhs ? $0.offset < $1.offset : lhs < rhs
        }.map(\.element)
    }

    /// Move a project as a group. Window rows retain independent activation identities.
    public static func moving(key: String, before anchor: String?, windows: [WindowInfo], saved: [String]) -> [String] {
        var keys: [String] = []
        for value in windows.map(\.projectKey) + saved where !keys.contains(value) { keys.append(value) }
        guard key != anchor else { return keys }
        keys.removeAll { $0 == key }
        keys.insert(key, at: anchor.flatMap { keys.firstIndex(of: $0) } ?? keys.endIndex)
        return keys
    }
}
