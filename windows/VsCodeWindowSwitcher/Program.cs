namespace VsCodeWindowSwitcher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "VsCodeWindowSwitcher.SingleInstance", out bool firstInstance);
        if (!firstInstance)
        {
            Native.ShowExistingInstance();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new SwitcherContext());
    }
}

internal sealed class SwitcherContext : ApplicationContext
{
    private readonly SwitcherForm form;
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip projectsMenu = new();
    private readonly ToolStripMenuItem alwaysOnTopItem;
    private bool exiting;

    public SwitcherContext()
    {
        var settings = AppSettings.Load();
        Localization.Initialize(settings.Language);
        Theme.SetMode(settings.ThemeMode);
        form = new SwitcherForm(settings);
        projectsMenu.Font = new Font("Segoe UI", 9.5f);
        projectsMenu.Renderer = new TrayMenuRenderer();
        form.FormClosing += (_, e) =>
        {
            if (exiting) return;
            e.Cancel = true;
            form.Hide();
        };
        var menu = new ContextMenuStrip { Renderer = new TrayMenuRenderer() };
        menu.Opening += (_, _) => { menu.BackColor = Theme.Surface; menu.ForeColor = Theme.Text; };
        menu.Items.Add(Localization.Get("Показать окна"), null, (_, _) => form.Open());
        alwaysOnTopItem = new ToolStripMenuItem(Localization.Get("Поверх остальных окон")) { Checked = settings.AlwaysOnTop };
        form.PinChanged += (_, _) => alwaysOnTopItem.Checked = settings.AlwaysOnTop;
        alwaysOnTopItem.Click += (_, _) => form.SetAlwaysOnTop(!settings.AlwaysOnTop);
        menu.Items.Add(alwaysOnTopItem);
        menu.Items.Add(Localization.Get("Настройки"), null, (_, _) => form.ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Localization.Get("Выход"), null, (_, _) => Exit());

        tray = new NotifyIcon
        {
            Icon = form.Icon,
            Text = Localization.Get("Окна VS Code — Ctrl+Alt+W"),
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowProjectsMenu();
        };
        tray.DoubleClick += (_, _) => { projectsMenu.Close(); form.Open(); };
        form.Open();
    }

    private void ShowProjectsMenu()
    {
        if (projectsMenu.Visible) { projectsMenu.Close(); return; }
        IReadOnlyList<CodeWindow> windows = form.GetTrayWindows();
        while (projectsMenu.Items.Count > 0)
        {
            ToolStripItem old = projectsMenu.Items[0];
            projectsMenu.Items.RemoveAt(0);
            old.Dispose();
        }
        projectsMenu.BackColor = Theme.Surface;
        projectsMenu.ForeColor = Theme.Text;
        projectsMenu.ShowImageMargin = false;
        projectsMenu.ShowCheckMargin = false;
        projectsMenu.ShowItemToolTips = true;

        projectsMenu.Items.AddRange(CreateProjectRows(windows, handle =>
        {
            projectsMenu.Close();
            form.ActivateWindow(handle);
        }));
        if (windows.Count == 0)
            projectsMenu.Items.Add(new ToolStripMenuItem(Localization.Get("Открытых проектов нет")) { Enabled = false });
        projectsMenu.Items.Add(new ToolStripSeparator());
        projectsMenu.Items.Add(Localization.Get("Открыть основное окно"), null, (_, _) => form.Open());
        projectsMenu.Show(Cursor.Position);
    }

    internal static ToolStripMenuItem[] CreateProjectRows(IReadOnlyList<CodeWindow> windows, Action<IntPtr> activate)
    {
        var nameCounts = windows.GroupBy(window => window.ProjectName, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.CurrentCultureIgnoreCase);
        return windows.Select(window =>
        {
            string label = nameCounts[window.ProjectName] > 1
                ? window.DisplayTitle + " — " + window.DisplaySubtitle : window.DisplayTitle;
            IntPtr handle = window.Handle;
            var row = new ToolStripMenuItem(label.Replace("&", "&&"))
            {
                ToolTipText = window.DisplaySubtitle,
                Padding = new Padding(8, 4, 8, 4)
            };
            row.Click += (_, _) => activate(handle);
            return row;
        }).ToArray();
    }

    private void Exit()
    {
        exiting = true;
        projectsMenu.Close();
        projectsMenu.Dispose();
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        form.Close();
        ExitThread();
    }
}
