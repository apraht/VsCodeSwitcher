using System.Text.Json;
using Microsoft.Win32;

namespace VsCodeWindowSwitcher;

internal enum CompactLayout { Vertical, Horizontal }

internal sealed class AppSettings
{
    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValue = "VsCodeWindowSwitcher";
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VsCodeWindowSwitcher", "settings.json");

    public string Language { get; set; } = "system";
    public bool AlwaysOnTop { get; set; }
    public bool KeepOpenAfterSwitch { get; set; }
    public bool CompactMode { get; set; } = true;
    public bool CompactShowAvatars { get; set; } = true;
    public CompactLayout CompactLayoutMode { get; set; } = CompactLayout.Vertical;
    public bool StripMode { get; set; }
    public bool StripPositionLocked { get; set; }
    public string? StripScreen { get; set; }
    public int? StripX { get; set; }
    public int? StripY { get; set; }
    public int? StripWidth { get; set; }
    public ThemeChoice ThemeMode { get; set; } = ThemeChoice.Dark;
    public List<string> ProjectOrder { get; set; } = [];
    public Dictionary<string, ProjectAvatarPreference> ProjectAvatars { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();
                loaded.ProjectOrder ??= [];
                loaded.ProjectAvatars = loaded.ProjectAvatars is null
                    ? new Dictionary<string, ProjectAvatarPreference>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, ProjectAvatarPreference>(loaded.ProjectAvatars, StringComparer.OrdinalIgnoreCase);
                if (!Enum.IsDefined(loaded.ThemeMode)) loaded.ThemeMode = ThemeChoice.Dark;
                if (!Enum.IsDefined(loaded.CompactLayoutMode)) loaded.CompactLayoutMode = CompactLayout.Vertical;
                return loaded;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (JsonException) { }
        return new AppSettings();
    }

    public void Save()
    {
        string directory = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(directory);
        string temporary = SettingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, SettingsPath, true);
    }

    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
            string? current = key?.GetValue(StartupValue) as string;
            return string.Equals(current, $"\"{Application.ExecutablePath}\"", StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
            if (value) key.SetValue(StartupValue, $"\"{Application.ExecutablePath}\"");
            else key.DeleteValue(StartupValue, false);
        }
    }
}
