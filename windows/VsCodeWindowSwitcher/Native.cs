using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace VsCodeWindowSwitcher;

internal static class Native
{
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", ExactSpelling = true)] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void ApplyThemeFrame(IntPtr hwnd)
    {
        int enabled = Theme.IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref enabled, sizeof(int));
        int caption = ColorTranslator.ToWin32(Theme.Background);
        int foreground = ColorTranslator.ToWin32(Theme.Text);
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36, ref foreground, sizeof(int));
    }

    public static void ShowExistingInstance()
    {
        EnumWindows((hwnd, _) =>
        {
            if (!Localization.IsAppWindowTitle(ReadTitle(hwnd))) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            try
            {
                using Process process = Process.GetProcessById((int)pid);
                if (process.ProcessName != "VsCodeWindowSwitcher") return true;
                PostMessage(hwnd, SwitcherForm.ShowExistingMessage, IntPtr.Zero, IntPtr.Zero);
                return false;
            }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            catch (System.ComponentModel.Win32Exception) { return true; }
        }, IntPtr.Zero);
    }

    public static bool HasOwnedDialog(IntPtr owner)
    {
        GetWindowThreadProcessId(owner, out uint ownerProcess);
        bool found = false;
        EnumWindows((hwnd, _) =>
        {
            if (hwnd == owner || !IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint process);
            if (process != ownerProcess) return true;
            IntPtr parent = GetWindow(hwnd, 4); // GW_OWNER
            for (int depth = 0; parent != IntPtr.Zero && depth < 8; depth++)
            {
                if (parent == owner) { found = true; return false; }
                parent = GetWindow(parent, 4);
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static List<CodeWindow> FindCodeWindows()
    {
        var found = new List<CodeWindow>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            if (GetWindow(hwnd, 4) != IntPtr.Zero) return true;
            string title = ReadTitle(hwnd);
            if (title.Length == 0) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            try
            {
                using Process process = Process.GetProcessById((int)pid);
                if (process.ProcessName is not ("Code" or "Code - Insiders" or "VSCodium")) return true;
                found.Add(new CodeWindow(hwnd, title, process.ProcessName));
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string ReadTitle(IntPtr hwnd)
    {
        int length = GetWindowTextLength(hwnd);
        if (length < 1) return "";
        var buffer = new StringBuilder(length + 1);
        return GetWindowText(hwnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : "";
    }
}
