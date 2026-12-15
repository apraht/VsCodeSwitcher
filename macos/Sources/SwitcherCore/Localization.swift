import Foundation

public enum AppLanguage {
    public static let available: [(code: String, name: String)] = [
        ("ru", "Русский"), ("en", "English"), ("zh-CN", "简体中文"),
        ("hi", "हिन्दी"), ("es", "Español"), ("ar", "العربية"), ("fr", "Français"),
        ("pt", "Português"),
        ("bn", "বাংলা"),
        ("id", "Bahasa Indonesia"),
        ("ur", "اردو"),
        ("de", "Deutsch"),
        ("ja", "日本語"),
        ("vi", "Tiếng Việt"),
        ("tr", "Türkçe"),
        ("it", "Italiano"),
        ("ko", "한국어"),
        ("ta", "தமிழ்"),
        ("te", "తెలుగు"),
        ("mr", "मराठी"),
        ("pa", "ਪੰਜਾਬੀ"),
        ("gu", "ગુજરાતી"),
        ("kn", "ಕನ್ನಡ"),
        ("th", "ไทย"),
        ("pl", "Polski"),
        ("uk", "Українська"),
        ("nl", "Nederlands"),
        ("ro", "Română"),
        ("hu", "Magyar"),
        ("el", "Ελληνικά"),
        ("cs", "Čeština"),
        ("sv", "Svenska"),
        ("fi", "Suomi"),
        ("da", "Dansk"),
        ("nb", "Norsk bokmål"),
        ("he", "עברית"),
        ("fa", "فارسی"),
        ("sw", "Kiswahili"),
        ("ne", "नेपाली"),
        ("ms", "Bahasa Melayu"),
        ("tl", "Filipino")
    ]
    private static let translations: [String: [String: String]] = {
        guard let url = Bundle.module.url(forResource: "Translations", withExtension: "json"),
              let data = try? Data(contentsOf: url),
              let value = try? JSONDecoder().decode([String: [String: String]].self, from: data) else { return [:] }
        return value
    }()
    public static var current: String {
        get { UserDefaults.standard.string(forKey: "VSCodeSwitcherLanguage") ?? "system" }
        set { UserDefaults.standard.set(newValue, forKey: "VSCodeSwitcherLanguage") }
    }
    private static let requiredKeys: Set<String> = {
        guard let url = Bundle.module.url(forResource: "RequiredKeys", withExtension: "json"),
              let data = try? Data(contentsOf: url),
              let keys = try? JSONDecoder().decode([String].self, from: data) else { return [] }
        return Set(keys)
    }()
    private static let reviewRequired: Set<String> = {
        guard let url = Bundle.module.url(forResource: "ReviewRequired", withExtension: "json"),
              let data = try? Data(contentsOf: url),
              let codes = try? JSONDecoder().decode([String].self, from: data) else { return [] }
        return Set(codes)
    }()
    public static func needsReview(_ code: String) -> Bool { reviewRequired.contains(code) }
    public static func isPartial(_ code: String) -> Bool {
        guard code != "ru" && code != "system" else { return false }
        guard !requiredKeys.isEmpty, let entries = translations[code] else { return true }
        return !requiredKeys.isSubset(of: Set(entries.keys))
    }
    public static func resolved(_ selection: String, preferredLanguages: [String] = Locale.preferredLanguages) -> String {
        if selection != "system", available.contains(where: { $0.code == selection }) { return selection }
        for preferred in preferredLanguages {
            let normalized = preferred.replacingOccurrences(of: "_", with: "-").lowercased()
            if let match = available.first(where: { $0.code.lowercased() == normalized }) { return match.code }
            let base = normalized.split(separator: "-").first.map(String.init) ?? normalized
            if let match = available.first(where: { $0.code.lowercased().split(separator: "-").first.map(String.init) == base }) { return match.code }
        }
        return "en"
    }
    public static func text(_ key: String, language: String) -> String {
        let resolvedLanguage = resolved(language)
        if resolvedLanguage == "ru" { return key }
        return translations[resolvedLanguage]?[key] ?? translations["en"]?[key] ?? key
    }
}

public func L(_ key: String) -> String { AppLanguage.text(key, language: AppLanguage.current) }
