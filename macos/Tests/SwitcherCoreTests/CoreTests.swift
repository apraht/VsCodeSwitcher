import XCTest
@testable import SwitcherCore

final class TitleParserTests: XCTestCase {
    func testMacTitleWithProfile() {
        XCTAssertEqual(TitleParser.parse("App.swift — Switcher — Work"), ParsedTitle(project: "Switcher", subtitle: "App.swift · Work"))
    }
    func testWindowsReferenceRemoteTitle() {
        XCTAssertEqual(TitleParser.parse("TASK-001 - Aurora [SSH: example-host] - ROADMAP.md - Visual Studio Code"), ParsedTitle(project: "Aurora", subtitle: "TASK-001 · ROADMAP.md", remote: "SSH: example-host"))
    }
    func testRemoteWithoutOpenTab() {
        XCTAssertEqual(TitleParser.parse("api [Dev Container: Node]"), ParsedTitle(project: "api", subtitle: "Нет открытой вкладки", remote: "Dev Container: Node"))
    }
    func testEmptyAndInsiders() {
        XCTAssertEqual(TitleParser.parse("").project, "Без проекта")
        XCTAssertEqual(TitleParser.parse("Visual Studio Code").subtitle, "Пустое окно")
        XCTAssertEqual(TitleParser.parse("a.ts - Project - Visual Studio Code - Insiders").project, "Project")
    }
    func testPreservesHyphensAndDirtyMarker() {
        XCTAssertEqual(TitleParser.parse("● file-name.swift — my-project").subtitle, "file-name.swift")
        XCTAssertEqual(TitleParser.parse("my-project").project, "my-project")
    }
    func testAmbiguousTitleRetainsAllComponents() {
        let parsed = TitleParser.parse("a — b — c — d")
        XCTAssertTrue(parsed.isAmbiguous)
        XCTAssertEqual(parsed.subtitle, "a · c · d")
    }
}

final class AttentionTests: XCTestCase {
    func testNumberedApprovalButtonsAndDisabledSubmit() {
        let approval = AttentionClassifier.classify(buttons: ["Show command menu (/)", "1 Allow once", "2 Deny"], labels: [], dialog: false, quality: .complete)
        XCTAssertTrue(approval.prompt)
        XCTAssertTrue(AttentionClassifier.classify(buttons: ["Submit answers"], labels: [], dialog: false, quality: .complete).prompt)
    }
    func testUnrelatedEditorButtonsAreNotClaudePrompt() {
        XCTAssertFalse(AttentionClassifier.classify(buttons: ["Accept", "Reject"], labels: ["Unread"], dialog: false, quality: .complete).prompt)
        XCTAssertFalse(AttentionClassifier.classify(buttons: ["Stop"], labels: [], dialog: false, quality: .complete).running)
    }
    func testUnavailableAndPartialDoNotFabricateCompletion() {
        var state = AttentionState()
        state.apply(.init(quality: .complete, running: true, composerVisible: true))
        state.apply(.init())
        state.apply(.init(quality: .partial, composerVisible: true))
        XCTAssertEqual(state.kind, .none)
        XCTAssertTrue(state.wasRunning)
        state.apply(.init(quality: .complete, composerVisible: true))
        XCTAssertEqual(state.kind, .completed)
    }
    func testQuestionOverridesUnread() {
        var state = AttentionState()
        state.apply(.init(quality: .complete, prompt: true, unread: true, composerVisible: true))
        XCTAssertEqual(state.kind, .question)
        state.acknowledge()
        XCTAssertEqual(state.kind, .question)
    }
    func testAcknowledgedUnreadDoesNotImmediatelyReturn() {
        var state = AttentionState()
        let unread = AttentionObservation(quality: .complete, unread: true, composerVisible: true)
        state.apply(unread); state.acknowledge(); state.apply(unread)
        XCTAssertEqual(state.kind, .none)
        state.apply(.init(quality: .complete, composerVisible: true))
        state.apply(unread)
        XCTAssertEqual(state.kind, .completed)
    }
    func testFocusAcknowledgesCompletionButNotQuestion() {
        var state = AttentionState()
        state.apply(.init(quality: .complete, unread: true, composerVisible: true), focused: true)
        XCTAssertEqual(state.kind, .none)
        state.apply(.init(quality: .complete, prompt: true), focused: true)
        XCTAssertEqual(state.kind, .question)
    }
    func testClosedDialogClearsQuestion() {
        var state = AttentionState()
        state.apply(.init(quality: .complete, prompt: true))
        state.apply(.init(quality: .complete))
        XCTAssertEqual(state.kind, .none)
    }
    func testPartialObservationCannotDowngradeExistingQuestion() {
        var state = AttentionState()
        state.apply(.init(quality: .complete, prompt: true))
        state.apply(.init(quality: .partial, unread: true, composerVisible: true))
        XCTAssertEqual(state.kind, .question)
        state.apply(.init(quality: .partial, running: true, composerVisible: true))
        XCTAssertEqual(state.kind, .question)
        state.apply(.init(quality: .complete, running: true, composerVisible: true))
        XCTAssertEqual(state.kind, .none)
    }
}

final class PersistenceAndOrderingTests: XCTestCase {
    func testMissingSettingsDefaultAndRoundTrip() throws {
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: directory) }
        let url = directory.appendingPathComponent("settings.json")
        XCTAssertEqual(try SettingsPersistence.load(from: url).mode, .vertical)
        var settings = Settings(); settings.mode = .strip; settings.language = "en"; settings.avatars["project"] = "👩🏽‍💻"
        try SettingsPersistence.save(settings, to: url)
        XCTAssertEqual(try SettingsPersistence.load(from: url).avatars["project"], "👩🏽‍💻")
        XCTAssertEqual(try SettingsPersistence.load(from: url).mode, .strip)
        XCTAssertEqual(try SettingsPersistence.load(from: url).language, "en")
    }
    func testOlderSettingsGetNewDefaultsWithoutLosingOrder() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: url) }
        try Data(#"{"version":1,"projectOrder":["a","b"]}"#.utf8).write(to: url)
        let settings = try SettingsPersistence.load(from: url)
        XCTAssertEqual(settings.projectOrder, ["a", "b"])
        XCTAssertTrue(settings.detectAttention)
        XCTAssertEqual(settings.mode, .vertical)
        XCTAssertEqual(settings.language, "system")
    }
    func testSavedFullModeIsPreserved() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: url) }
        try Data(#"{"version":1,"mode":"full"}"#.utf8).write(to: url)
        XCTAssertEqual(try SettingsPersistence.load(from: url).mode, .full)
    }
    func testCorruptAndFutureSettingsDoNotSilentlyOverwrite() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: url) }
        for text in ["{broken", #"{"version":99}"#] {
            try Data(text.utf8).write(to: url)
            XCTAssertThrowsError(try SettingsPersistence.load(from: url))
            XCTAssertEqual(try String(contentsOf: url, encoding: .utf8), text)
        }
    }
    func testDuplicateWindowsRetainIdentityAndMoveAsProject() {
        let a = WindowInfo(pid: 1, bundleID: "code", rawTitle: "one.swift — A")
        let a2 = WindowInfo(pid: 1, bundleID: "code", rawTitle: "two.swift — A")
        let b = WindowInfo(pid: 1, bundleID: "code", rawTitle: "B")
        XCTAssertNotEqual(a.id, a2.id)
        XCTAssertEqual(a.projectKey, a2.projectKey)
        let order = ProjectOrdering.moving(key: b.projectKey, before: a.projectKey, windows: [a, a2, b], saved: ["closed"])
        XCTAssertEqual(order, [b.projectKey, a.projectKey, "closed"])
        XCTAssertEqual(ProjectOrdering.sorted([a, a2, b], order: order).map(\.id), [b.id, a.id, a2.id])
    }
    func testRepeatedOrderEntriesAndMissingProjects() {
        let a = WindowInfo(pid: 1, bundleID: "code", rawTitle: "A")
        let b = WindowInfo(pid: 1, bundleID: "code", rawTitle: "B")
        XCTAssertEqual(ProjectOrdering.sorted([a, b], order: [b.projectKey, b.projectKey]).map(\.id), [b.id, a.id])
    }
    func testDisconnectedMonitorGeometryClampsToVisibleArea() {
        let old = PanelPlacement(displayID: "gone", x: 1800, y: -50, width: 2000, height: 56)
        let restored = old.clamped(availableWidth: 1280, availableHeight: 800, minimumWidth: 68, minimumHeight: 56)
        XCTAssertEqual(restored.x, 0); XCTAssertEqual(restored.y, 0); XCTAssertEqual(restored.width, 1280)
        let tiny = PanelPlacement(displayID: "screen", x: 10, y: 10, width: 3, height: 1).clamped(availableWidth: 1000, availableHeight: 800, minimumWidth: 68, minimumHeight: 56)
        XCTAssertEqual(tiny.width, 68); XCTAssertEqual(tiny.height, 56)
    }
}

final class LocalizationTests: XCTestCase {
    func testLanguageOptions() {
        XCTAssertEqual(AppLanguage.available.count, 41)
        XCTAssertEqual(Set(AppLanguage.available.map(\.code)).count, 41)
        for language in AppLanguage.available where language.code != "ru" {
            XCTAssertNotEqual(AppLanguage.text("Настройки", language: language.code), "Настройки", language.code)
        }
    }
    func testNewlyCompletedLanguages() {
        for code in ["de", "ja", "it", "uk", "pl", "tr", "id", "nl", "sv", "ms"] {
            XCTAssertFalse(AppLanguage.isPartial(code))
            XCTAssertNotEqual(AppLanguage.text("Разрешить доступ…", language: code), AppLanguage.text("Разрешить доступ…", language: "en"), code)
        }
        for code in ["bn", "ur", "ta", "te", "mr", "pa", "gu", "kn", "ko", "vi", "th", "ne", "he", "fa", "sw", "tl"] {
            XCTAssertFalse(AppLanguage.isPartial(code), code)
        }
        for code in ["ha", "yo", "jv", "zu", "zz"] {
            XCTAssertTrue(AppLanguage.isPartial(code), code)
        }
        XCTAssertFalse(AppLanguage.needsReview("am"))
        XCTAssertTrue(AppLanguage.isPartial("am"))
    }
    func testSystemLanguageSelection() {
        XCTAssertEqual(AppLanguage.resolved("system", preferredLanguages: ["zh-Hans-CN"]), "zh-CN")
        XCTAssertEqual(AppLanguage.resolved("system", preferredLanguages: ["xx-XX", "fr-CA"]), "fr")
        XCTAssertEqual(AppLanguage.resolved("system", preferredLanguages: ["xx-XX"]), "en")
        XCTAssertEqual(AppLanguage.resolved("es", preferredLanguages: ["ru"]), "es")
        XCTAssertEqual(AppLanguage.resolved("am", preferredLanguages: ["ru-RU"]), "ru")
        XCTAssertEqual(AppLanguage.resolved("ha", preferredLanguages: ["de-DE"]), "de")
    }
    func testTranslationsAndFallback() {
        XCTAssertEqual(AppLanguage.text("Настройки", language: "en"), "Settings")
        XCTAssertEqual(AppLanguage.text("Настройки", language: "ru"), "Настройки")
        XCTAssertEqual(AppLanguage.text("unknown", language: "en"), "unknown")
    }
}
