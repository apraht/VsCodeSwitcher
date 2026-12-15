using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace VsCodeWindowSwitcher;

internal readonly record struct AttentionObservation(
    bool Available, AttentionKind Prompt, bool ClaudeRunning, bool ClaudeUnread, bool ClaudeStatusVisible);

internal static class AttentionDetector
{
    private static readonly Condition Buttons =
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
    private static readonly Condition ClaudeStatusLabels = new OrCondition(
        new PropertyCondition(AutomationElement.NameProperty, "Unread"),
        new PropertyCondition(AutomationElement.NameProperty, "Open in a tab — awaiting input"),
        new PropertyCondition(AutomationElement.NameProperty, "Open in another VS Code window — awaiting input"));

    public static AttentionKind Detect(IntPtr handle) => Observe(handle).Prompt;

    public static AttentionObservation Observe(IntPtr handle)
    {
        if (!Native.IsWindow(handle)) return default;
        bool ownedDialog = Native.HasOwnedDialog(handle);

        try
        {
            var root = AutomationElement.FromHandle(handle);
            var buttons = root.FindAll(TreeScope.Descendants, Buttons);
            var names = new List<string>(Math.Min(buttons.Count, 1024));
            for (int i = 0; i < buttons.Count && i < 1024; i++)
            {
                string name = buttons[i].Current.Name;
                if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
            }
            var statusLabels = root.FindAll(TreeScope.Descendants, ClaudeStatusLabels);
            var labels = new List<string>(Math.Min(statusLabels.Count, 64));
            for (int i = 0; i < statusLabels.Count && i < 64; i++)
                labels.Add(statusLabels[i].Current.Name);
            return ClassifyObservation(names, labels, ownedDialog);
        }
        catch (ElementNotAvailableException) { return default; }
        catch (COMException) { return default; }
        catch (InvalidOperationException) { return default; }
        catch (UnauthorizedAccessException) { return default; }
    }

    internal static AttentionObservation ClassifyObservation(
        IEnumerable<string> buttonNames, IEnumerable<string> statusLabels, bool ownedDialog = false)
    {
        string[] buttons = buttonNames.ToArray();
        string[] labels = statusLabels.ToArray();
        bool claudeComposer = buttons.Any(name => name.Equals("Show command menu (/)", StringComparison.OrdinalIgnoreCase));
        bool running = claudeComposer && buttons.Any(name => name.Equals("Stop", StringComparison.OrdinalIgnoreCase));
        bool composer = claudeComposer || buttons.Any(name => name.Equals("Send message", StringComparison.OrdinalIgnoreCase));
        bool unread = labels.Any(name => name.Equals("Unread", StringComparison.OrdinalIgnoreCase));
        bool awaitingInput = labels.Any(name => name.EndsWith("— awaiting input", StringComparison.OrdinalIgnoreCase));
        AttentionKind prompt = ownedDialog ? AttentionKind.Dialog : ClassifyButtons(buttons);
        if (prompt == AttentionKind.None && awaitingInput) prompt = AttentionKind.Chat;
        return new AttentionObservation(true, prompt, running, unread, composer || labels.Length > 0);
    }

    internal static AttentionKind ClassifyButtons(IEnumerable<string> buttonNames)
    {
        string[] names = buttonNames.Select(NormalizeButtonName).ToArray();
        bool approval = names.Any(name => StartsWithAny(name, "allow", "approve", "accept", "разрешить", "одобрить", "принять"));
        bool denial = names.Any(name => StartsWithAny(name, "deny", "reject", "decline", "запретить", "отклонить", "отказать"));
        bool cancel = names.Any(name => StartsWithAny(name, "cancel", "отмена"));
        if (approval && (denial || cancel)) return AttentionKind.Chat;

        bool yes = names.Any(name => name is "yes" or "да" or "ok" or "ок" or "confirm" or "подтвердить" ||
            StartsWithAny(name, "yes,", "да,", "ok,", "confirm "));
        bool no = names.Any(name => name is "no" or "нет" || StartsWithAny(name, "no,", "нет,", "cancel", "отмена"));
        if (yes && no) return names.Any(name => StartsWithAny(name, "yes,", "no,"))
            ? AttentionKind.Chat : AttentionKind.Dialog;

        bool submit = names.Any(name => StartsWithAny(name, "submit answers", "send answer", "отправить ответ"));
        bool skip = names.Any(name => StartsWithAny(name, "skip", "пропустить"));
        return submit || skip && names.Any(name => StartsWithAny(name, "submit", "send answer", "отправить ответ"))
            ? AttentionKind.Chat : AttentionKind.None;
    }

    private static string NormalizeButtonName(string name)
    {
        string normalized = name.Trim().ToLowerInvariant();
        int index = 0;
        while (index < normalized.Length && char.IsDigit(normalized[index])) index++;
        return index > 0 && index < normalized.Length && char.IsWhiteSpace(normalized[index])
            ? normalized[(index + 1)..].TrimStart() : normalized;
    }

    private static bool StartsWithAny(string name, params string[] prefixes) =>
        prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
}
