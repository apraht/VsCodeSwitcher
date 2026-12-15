namespace VsCodeWindowSwitcher;

internal enum AttentionKind { None, Chat, Dialog, Completed }

internal sealed class CodeWindow
{
    public IntPtr Handle { get; }
    public string RawTitle { get; }
    public string ProcessName { get; }
    public string ProjectKey { get; }
    public string ProjectName { get; }
    public string Subtitle { get; }
    public string RemoteLabel { get; }
    public string DisplayTitle => IsEmptyEditor ? Localization.Get("Без проекта") : ProjectName;
    public string DisplaySubtitle => (IsEmptyEditor ? Localization.Get("Пустое окно") :
        Subtitle == "Нет открытой вкладки" ? Localization.Get("Нет открытой вкладки") : Subtitle)
        + (RemoteLabel.Length == 0 ? "" : " · " + RemoteLabel);
    private bool IsEmptyEditor => RawTitle.Trim() is "" or "Visual Studio Code" or "Visual Studio Code - Insiders" or "VSCodium";
    public AttentionKind Attention { get; set; }
    public bool ClaudeWasRunning { get; set; }

    public void ApplyAttention(AttentionObservation observation)
    {
        if (!observation.Available) return;
        if (observation.ClaudeRunning)
        {
            ClaudeWasRunning = true;
            Attention = observation.Prompt;
            return;
        }
        bool justCompleted = ClaudeWasRunning;
        ClaudeWasRunning = false;
        Attention = observation.Prompt != AttentionKind.None ? observation.Prompt :
            observation.ClaudeUnread || justCompleted ? AttentionKind.Completed :
            Attention == AttentionKind.Completed && !observation.ClaudeStatusVisible ? AttentionKind.Completed :
            AttentionKind.None;
    }

    public CodeWindow(IntPtr handle, string rawTitle, string processName)
    {
        Handle = handle;
        RawTitle = rawTitle;
        ProcessName = processName;
        (ProjectKey, Subtitle) = ParseTitle(rawTitle);
        (ProjectName, RemoteLabel) = SplitRemoteLabel(ProjectKey);
    }

    internal static (string ProjectName, string Subtitle) ParseTitle(string raw)
    {
        string title = raw.Trim();
        foreach (string suffix in new[] { " - Visual Studio Code - Insiders", " - Visual Studio Code", " - VSCodium" })
        {
            if (!title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            title = title[..^suffix.Length].Trim();
            break;
        }

        if (title is "" or "Visual Studio Code" or "Visual Studio Code - Insiders" or "VSCodium")
            return ("Без проекта", "Пустое окно");

        while (title.EndsWith(" -", StringComparison.Ordinal)) title = title[..^2].TrimEnd();
        string[] parts = title.Split(" - ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return (parts[0], "Нет открытой вкладки");

        int projectIndex = Array.FindIndex(parts, part => SplitRemoteLabel(part).RemoteLabel.Length > 0);
        if (projectIndex < 0) projectIndex = 1;
        string project = parts[projectIndex];
        string subtitle = string.Join(" · ", parts.Where((_, index) => index != projectIndex));
        return (project, subtitle);
    }

    private static (string ProjectName, string RemoteLabel) SplitRemoteLabel(string project)
    {
        if (!project.EndsWith(']')) return (project, "");
        foreach (string prefix in new[] { " [SSH:", " [WSL:", " [Dev Container:", " [Codespaces:" })
        {
            int start = project.LastIndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (start < 0) continue;
            string name = project[..start].TrimEnd();
            string remote = project[(start + 2)..^1].Trim();
            if (name.Length > 0 && remote.Length > 0) return (name, remote);
        }
        return (project, "");
    }

    public override string ToString() => ProjectName;
}
