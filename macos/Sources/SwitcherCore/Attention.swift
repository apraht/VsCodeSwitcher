import Foundation

public enum AttentionKind: String, Codable, Sendable { case none, question, completed }
public enum ObservationQuality: String, Sendable { case unavailable, partial, complete }

public struct AttentionObservation: Sendable {
    public var quality: ObservationQuality
    public var prompt: Bool
    public var running: Bool
    public var unread: Bool
    public var composerVisible: Bool
    public init(quality: ObservationQuality = .unavailable, prompt: Bool = false, running: Bool = false, unread: Bool = false, composerVisible: Bool = false) {
        self.quality = quality; self.prompt = prompt; self.running = running; self.unread = unread; self.composerVisible = composerVisible
    }
}

public struct AttentionState: Equatable, Sendable {
    public private(set) var kind: AttentionKind = .none
    public private(set) var wasRunning = false
    public private(set) var quality: ObservationQuality = .unavailable
    private var dismissedUnread = false
    public init() {}

    public mutating func acknowledge() {
        if kind == .completed { kind = .none; dismissedUnread = true }
    }

    public mutating func apply(_ observation: AttentionObservation, focused: Bool = false) {
        quality = observation.quality
        guard quality != .unavailable else { return }
        if observation.running { wasRunning = true; dismissedUnread = false }
        if observation.prompt { kind = .question; return }
        if observation.running {
            if quality == .complete || kind != .question { kind = .none }
            return
        }
        if observation.unread && !dismissedUnread && (quality == .complete || kind != .question) { kind = .completed }
        // An incomplete traversal cannot prove that generation has stopped or a prompt has gone.
        guard quality == .complete else {
            if focused { acknowledge() }
            return
        }
        if observation.composerVisible {
            if wasRunning || (observation.unread && !dismissedUnread) { kind = .completed }
            else if kind == .question || !observation.unread { kind = .none }
            wasRunning = false
            if !observation.unread { dismissedUnread = false }
        } else if kind == .question {
            kind = .none
        }
        if focused { acknowledge() }
    }
}

public enum AttentionClassifier {
    public static func classify(buttons: [String], labels: [String], dialog: Bool, quality: ObservationQuality) -> AttentionObservation {
        let names = buttons.map(normalize)
        let values = labels.map { $0.lowercased().trimmingCharacters(in: .whitespacesAndNewlines) }
        let claude = names.contains("show command menu (/)")
        let composer = claude || names.contains("send message") || names.contains("отправить сообщение")
        let approval = names.contains { starts($0, ["allow", "approve", "accept", "разрешить", "одобрить", "принять"]) }
        let denial = names.contains { starts($0, ["deny", "reject", "decline", "запретить", "отклонить", "отказать", "cancel", "отмена"]) }
        let yes = names.contains { ["yes", "да", "ok", "ок", "confirm", "подтвердить"].contains($0) || starts($0, ["yes,", "да,"]) }
        let no = names.contains { ["no", "нет", "cancel", "отмена"].contains($0) || starts($0, ["no,", "нет,"]) }
        let submit = names.contains { starts($0, ["submit answers", "send answer", "отправить ответ"]) }
        let awaiting = values.contains { $0.hasSuffix("— awaiting input") }
        // Only use broad button pairs inside a chat or an actual modal dialog.
        let prompt = dialog || awaiting || submit || ((composer || claude) && ((approval && denial) || (yes && no)))
        return AttentionObservation(quality: quality, prompt: prompt,
            running: claude && names.contains("stop"),
            unread: values.contains("unread") && (composer || awaiting), composerVisible: composer || awaiting)
    }

    private static func normalize(_ text: String) -> String {
        let lowered = text.lowercased().trimmingCharacters(in: .whitespacesAndNewlines)
        let suffix = lowered.drop(while: { $0.isNumber })
        return suffix.first?.isWhitespace == true ? suffix.trimmingCharacters(in: .whitespaces) : lowered
    }
    private static func starts(_ text: String, _ prefixes: [String]) -> Bool { prefixes.contains { text.hasPrefix($0) } }
}
