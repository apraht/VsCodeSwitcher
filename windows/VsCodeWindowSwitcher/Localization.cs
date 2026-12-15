using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace VsCodeWindowSwitcher;

internal sealed record LanguageOption(string Code, string Name)
{
    public override string ToString() => Name + (Localization.IsPartial(Code) ? " *" : Localization.NeedsReview(Code) ? " †" : "");
}

internal static class Localization
{
    public static readonly LanguageOption[] Languages = [
        new("ru", "Русский"),
        new("en", "English"),
        new("zh-CN", "简体中文"),
        new("hi", "हिन्दी"),
        new("es", "Español"),
        new("ar", "العربية"),
        new("fr", "Français"),
        new("pt", "Português"),
        new("bn", "বাংলা"),
        new("id", "Bahasa Indonesia"),
        new("ur", "اردو"),
        new("de", "Deutsch"),
        new("ja", "日本語"),
        new("vi", "Tiếng Việt"),
        new("tr", "Türkçe"),
        new("it", "Italiano"),
        new("ko", "한국어"),
        new("ta", "தமிழ்"),
        new("te", "తెలుగు"),
        new("mr", "मराठी"),
        new("pa", "ਪੰਜਾਬੀ"),
        new("gu", "ગુજરાતી"),
        new("kn", "ಕನ್ನಡ"),
        new("th", "ไทย"),
        new("pl", "Polski"),
        new("uk", "Українська"),
        new("nl", "Nederlands"),
        new("ro", "Română"),
        new("hu", "Magyar"),
        new("el", "Ελληνικά"),
        new("cs", "Čeština"),
        new("sv", "Svenska"),
        new("fi", "Suomi"),
        new("da", "Dansk"),
        new("nb", "Norsk bokmål"),
        new("he", "עברית"),
        new("fa", "فارسی"),
        new("sw", "Kiswahili"),
        new("ne", "नेपाली"),
        new("ms", "Bahasa Melayu"),
        new("tl", "Filipino")
    ];
    private static readonly Dictionary<string, Dictionary<string, string>> Catalog = LoadCatalog();
    private static readonly string[] RequiredKeys = LoadStringList("RequiredKeys.json");
    private static readonly string[] ReviewRequired = LoadStringList("ReviewRequired.json");
    private static string language = "en";

    public static void Initialize(string? choice)
    {
        if (!string.IsNullOrEmpty(choice) && choice != "system" && Languages.Any(item => item.Code == choice)) { language = choice; return; }
        var culture = CultureInfo.CurrentUICulture;
        while (!string.IsNullOrEmpty(culture.Name))
        {
            var match = Languages.FirstOrDefault(item => string.Equals(item.Code, culture.Name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Code.Split('-')[0], culture.TwoLetterISOLanguageName, StringComparison.OrdinalIgnoreCase));
            if (match is not null) { language = match.Code; return; }
            culture = culture.Parent;
        }
        language = "en";
    }

    public static bool IsAppWindowTitle(string title) => title == "Окна VS Code" ||
        Catalog.Values.Any(entries => entries.TryGetValue("Окна VS Code", out var value) && value == title);
    public static bool IsRussian => language == "ru";
    public static bool NeedsReview(string code) => ReviewRequired.Contains(code);
    public static bool IsPartial(string code) => code != "system" && code != "ru" &&
        (RequiredKeys.Length == 0 || !Catalog.TryGetValue(code, out var entries) || RequiredKeys.Any(key => !entries.ContainsKey(key)));

    public static string Get(string key)
    {
        if (language == "ru") return key;
        if (Catalog.TryGetValue(language, out var entries) && entries.TryGetValue(key, out var text)) return text;
        return Catalog.TryGetValue("en", out var english) && english.TryGetValue(key, out var fallback) ? fallback : key;
    }

    private static string[] LoadStringList(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        return stream is null ? [] : JsonSerializer.Deserialize<string[]>(stream) ?? [];
    }

    private static Dictionary<string, Dictionary<string, string>> LoadCatalog()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Translations.json");
        return stream is null ? new() : JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream) ?? new();
    }
}
