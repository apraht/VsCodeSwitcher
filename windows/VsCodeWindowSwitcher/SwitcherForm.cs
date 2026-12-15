using System.Drawing.Drawing2D;

namespace VsCodeWindowSwitcher;

internal sealed class SwitcherForm : Form
{
    internal const int ShowExistingMessage = 0x8001;
    private const int HotkeyId = 0x7051;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkW = 0x57;

    private readonly AppSettings settings;
    private readonly SearchField search = new();
    private readonly SmoothListBox list = new();
    private readonly Label heading = new();
    private readonly Label description = new();
    private readonly Label count = new();
    private readonly Label section = new();
    private readonly Label reorderHint = new();
    private readonly Label attentionSummary = new();
    private readonly Label footer = new();
    private readonly Label empty = new();
    private readonly UiButton pinButton = new();
    private readonly UiButton shrinkButton = new();
    private readonly UiButton stripButton = new();
    private readonly UiButton editButton = new();
    private readonly UiButton refreshButton = new();
    private readonly UiButton settingsButton = new();
    private readonly ToolTip sidebarTip = new();
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 1800 };
    private readonly System.Windows.Forms.Timer placementTimer = new() { Interval = 450 };
    private readonly Font projectFont = new("Segoe UI Semibold", 10, FontStyle.Bold);
    private readonly Font subtitleFont = new("Segoe UI", 8.5f);
    private List<CodeWindow> windows = [];
    private readonly HashSet<IntPtr> manuallyMarked = [];
    private bool hotkeyRegistered;
    private bool wasShown;
    private IntPtr registeredHandle;
    private bool placed;
    private bool hasRefreshed;
    private bool dragging;
    private bool dragStarted;
    private Point dragStart;
    private SettingsForm? settingsDialog;
    private bool attentionScanRunning;
    private DateTime nextAttentionScanUtc;
    private bool showOnlyAttention;
    private bool compactMode;
    private bool stripMode;
    private bool restoringStripPlacement;
    private CompactLayout appliedCompactLayout = CompactLayout.Vertical;
    private int expandedWidth = 650;
    private int expandedHeight = 900;
    private int horizontalHeaderWidth;
    private bool editMode;
    private int menuPressedIndex = -1;
    private int tooltipIndex = -1;

    private bool TinyStrip => stripMode && ClientSize.Width <= D(120);
    private int StripGripWidth => TinyStrip ? D(14) : D(22);
    private int StripResizeWidth => TinyStrip ? D(6) : D(8);

    public event EventHandler? PinChanged;

    public SwitcherForm(AppSettings settings)
    {
        this.settings = settings;
        Text = Localization.Get("Окна VS Code");
        Icon = Theme.AppIcon;
        Size = new Size(650, 900);
        MinimumSize = new Size(540, 420);
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.Sizable;
        DoubleBuffered = true;
        ResizeRedraw = true;
        ShowInTaskbar = true;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9);
        KeyPreview = true;
        TopMost = settings.AlwaysOnTop;

        heading.Text = Localization.Get("Окна VS Code");
        heading.Font = new Font("Segoe UI Semibold", 17, FontStyle.Bold);
        heading.ForeColor = Theme.Text;
        heading.AutoSize = true;

        description.Text = Localization.Get("Быстрый переход между проектами");
        description.Tag = "muted";
        description.ForeColor = Theme.Muted;
        description.AutoSize = true;

        count.Text = Localization.Get("0 окон");
        count.Tag = "muted";
        count.ForeColor = Theme.Muted;
        count.AutoSize = true;

        pinButton.IconKind = UiIcon.Pin;
        pinButton.AccessibleName = Localization.Get("Закрепить окно поверх остальных");
        pinButton.Click += (_, _) => SetAlwaysOnTop(!settings.AlwaysOnTop);
        shrinkButton.IconKind = UiIcon.SidebarCollapse;
        shrinkButton.Style = UiButtonStyle.Outline;
        shrinkButton.AccessibleName = Localization.Get("Свернуть список до названий проектов");
        sidebarTip.SetToolTip(shrinkButton, shrinkButton.AccessibleName);
        shrinkButton.Click += (_, _) => SetCompactMode(!compactMode);
        stripButton.IconKind = UiIcon.Strip;
        stripButton.Style = UiButtonStyle.Outline;
        stripButton.AccessibleName = Localization.Get("Показать только проекты");
        sidebarTip.SetToolTip(stripButton, Localization.Get("Свернуть до ленты проектов"));
        stripButton.Click += (_, _) => SetStripMode(true);
        editButton.IconKind = UiIcon.Edit;
        editButton.Style = UiButtonStyle.Ghost;
        editButton.AccessibleName = Localization.Get("Настроить значки проектов");
        sidebarTip.SetToolTip(editButton, editButton.AccessibleName);
        editButton.Click += (_, _) => SetEditMode(!editMode);
        refreshButton.IconKind = UiIcon.Refresh;
        refreshButton.Style = UiButtonStyle.Outline;
        refreshButton.AccessibleName = Localization.Get("Обновить список окон");
        refreshButton.Click += (_, _) => RefreshWindows();
        settingsButton.IconKind = UiIcon.Settings;
        settingsButton.Style = UiButtonStyle.Outline;
        settingsButton.AccessibleName = Localization.Get("Настройки");
        settingsButton.Click += (_, _) => ShowSettings();

        search.Input.TextChanged += (_, _) => Filter();
        search.Input.KeyDown += SearchKeyDown;

        section.Text = Localization.Get("Проекты");
        section.Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold);
        section.ForeColor = Theme.Text;
        section.AutoSize = true;
        reorderHint.Text = Localization.Get("Перетащите строки, чтобы изменить порядок");
        reorderHint.Tag = "muted";
        reorderHint.ForeColor = Theme.Muted;
        reorderHint.AutoSize = true;

        attentionSummary.Tag = "attention";
        attentionSummary.ForeColor = Theme.AttentionText;
        attentionSummary.AutoSize = true;
        attentionSummary.Visible = false;
        attentionSummary.Cursor = Cursors.Hand;
        attentionSummary.Click += (_, _) =>
        {
            showOnlyAttention = !showOnlyAttention;
            Filter((list.SelectedItem as CodeWindow)?.Handle ?? IntPtr.Zero, list.Items.Count > 0 ? list.TopIndex : 0);
        };

        list.BackColor = Theme.Background;
        list.ForeColor = Theme.Text;
        list.ItemHeight = 60;
        list.ItemWidthProvider = GetHorizontalItemWidth;
        list.AllowDrop = true;
        list.DrawItem += DrawWindow;
        list.MouseMove += ListMouseMove;
        list.MouseLeave += (_, _) => { SetHoveredIndex(-1); menuPressedIndex = -1; };
        list.MouseDown += ListMouseDown;
        list.MouseUp += ListMouseUp;
        list.DragOver += ListDragOver;
        list.DragLeave += (_, _) => list.EndDragVisual();
        list.DragDrop += ListDragDrop;
        list.KeyDown += ListKeyDown;

        empty.ForeColor = Theme.Muted;
        empty.Tag = "muted";
        empty.Font = new Font("Segoe UI", 10);
        empty.TextAlign = ContentAlignment.MiddleCenter;
        empty.Visible = false;

        footer.Text = Localization.Get("↑ ↓  выбрать     Enter  открыть     Ctrl+Alt+W  вызвать");
        footer.Tag = "muted";
        footer.ForeColor = Theme.Muted;
        footer.AutoSize = true;

        Controls.AddRange([heading, description, count, pinButton, shrinkButton, stripButton,
            editButton, refreshButton, settingsButton,
            search, section, reorderHint, attentionSummary, list, empty, footer]);
        Resize += (_, _) => { LayoutControls(); if (stripMode) list.RefreshLayout(); Invalidate(true); QueueStripPlacement(); };
        Move += (_, _) =>
        {
            if (stripMode && settings.StripPositionLocked && !restoringStripPlacement && placed && IsHandleCreated)
                BeginInvoke(new Action(RestoreStripPlacement));
            else QueueStripPlacement();
        };
        MouseUp += (_, e) => { if (stripMode && e.Button == MouseButtons.Right) ShowStripMenu(Cursor.Position, null); };
        placementTimer.Tick += (_, _) => { placementTimer.Stop(); SaveCurrentStripPlacement(); };
        Shown += (_, _) =>
        {
            wasShown = true;
            RegisterHotkey();
        };
        FormClosed += (_, _) =>
        {
            refreshTimer.Stop();
            refreshTimer.Dispose();
            placementTimer.Stop();
            placementTimer.Dispose();
            sidebarTip.Dispose();
            if (hotkeyRegistered) Native.UnregisterHotKey(registeredHandle, HotkeyId);
            projectFont.Dispose();
            subtitleFont.Dispose();
        };
        refreshTimer.Tick += (_, _) =>
        {
            if (Theme.SyncWithSystem()) ApplyTheme();
            if (!dragging && (!Visible || !list.ClientRectangle.Contains(list.PointToClient(Cursor.Position))))
                RefreshWindows();
            RefreshAttention();
        };
        refreshTimer.Start();
        ApplySettings();
        if (settings.CompactMode) SetCompactMode(true, save: false);
        LayoutControls();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == ShowExistingMessage) { Open(); return; }
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId)
        {
            if (Visible && !settings.AlwaysOnTop) Hide(); else Open();
            return;
        }
        if (m.Msg == 0x0084)
        {
            long coordinates = m.LParam.ToInt64();
            int hit = StripHitTest(new Point(unchecked((short)(coordinates & 0xFFFF)),
                unchecked((short)((coordinates >> 16) & 0xFFFF))));
            if (hit != 0) { m.Result = (IntPtr)hit; return; }
        }
        base.WndProc(ref m);
    }

    internal int StripHitTest(Point screenPoint)
    {
        if (!stripMode) return 0;
        Point point = PointToClient(screenPoint);
        if (!ClientRectangle.Contains(point)) return 0;
        if (settings.StripPositionLocked) return 1; // HTCLIENT
        if (point.X < D(4)) return 10; // HTLEFT
        if (point.X >= ClientSize.Width - StripResizeWidth) return 11; // HTRIGHT
        if (point.X < StripGripWidth) return 2; // HTCAPTION
        return 1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!stripMode) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var grip = new SolidBrush(Theme.Muted);
        int centerY = ClientSize.Height / 2;
        for (int row = -1; row <= 1; row++)
            for (int column = 0; column < 2; column++)
                e.Graphics.FillEllipse(grip, D((TinyStrip ? 4 : 7) + column * 5), centerY + D(row * 5) - D(1), D(2), D(2));
        using var border = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.ApplyThemeFrame(Handle);
        if (wasShown) RegisterHotkey();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (hotkeyRegistered)
        {
            Native.UnregisterHotKey(registeredHandle, HotkeyId);
            hotkeyRegistered = false;
        }
        base.OnHandleDestroyed(e);
    }

    private void RegisterHotkey()
    {
        if (hotkeyRegistered && registeredHandle == Handle) return;
        registeredHandle = Handle;
        hotkeyRegistered = Native.RegisterHotKey(Handle, HotkeyId, ModControl | ModAlt | ModNoRepeat, VkW);
        if (!hotkeyRegistered)
            footer.Text = Localization.Get("Ctrl+Alt+W занято · Открывайте через панель задач или трей");
    }

    public void Open()
    {
        RefreshWindows();
        if (!placed)
        {
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (!compactMode || settings.CompactLayoutMode == CompactLayout.Vertical)
                Height = Math.Clamp(D(295 + Math.Min(windows.Count, 10) * 60), MinimumSize.Height,
                    Math.Max(MinimumSize.Height, area.Height - D(24)));
            Width = Math.Min(Width, area.Width - 24);
            Height = Math.Min(Height, area.Height - 24);
            Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
            Top = area.Top + Math.Max(0, (area.Height - Height) / 3);
            if (stripMode) RestoreStripPlacement();
            placed = true;
        }
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        Activate();
        if (compactMode) list.Focus(); else search.Input.Focus();
        RefreshAttention();
    }

    public new void Hide()
    {
        SaveCurrentStripPlacement();
        base.Hide();
    }

    public void ShowSettings()
    {
        if (!Visible) Open();
        if (settingsDialog is { IsDisposed: false })
        {
            if (!settingsDialog.Visible) settingsDialog.Show(this);
            if (settingsDialog.WindowState == FormWindowState.Minimized)
                settingsDialog.WindowState = FormWindowState.Normal;
            settingsDialog.BringToFront();
            settingsDialog.Activate();
            return;
        }

        var dialog = new SettingsForm(settings, ApplySettings)
        {
            StartPosition = FormStartPosition.Manual,
            TopMost = settings.AlwaysOnTop
        };
        Rectangle area = Screen.FromControl(this).WorkingArea;
        dialog.Location = new Point(
            Math.Clamp(Left + (Width - dialog.Width) / 2, area.Left, Math.Max(area.Left, area.Right - dialog.Width)),
            Math.Clamp(Top + (Height - dialog.Height) / 2, area.Top, Math.Max(area.Top, area.Bottom - dialog.Height)));
        settingsDialog = dialog;
        dialog.FormClosed += (_, _) => settingsDialog = null;
        dialog.Show(this);
        dialog.BringToFront();
        dialog.Activate();
    }

    public void SetAlwaysOnTop(bool value)
    {
        settings.AlwaysOnTop = value;
        ApplySettings();
        SaveSettings();
    }

    private void SetCompactMode(bool value, bool save = true)
    {
        if (compactMode == value) return;
        if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
        int topIndex = list.TopIndex;
        if (value) { expandedWidth = Width; expandedHeight = Height; }
        compactMode = value;
        settings.CompactMode = value;
        ApplyCompactGeometry();
        shrinkButton.IconKind = value ? UiIcon.SidebarExpand : UiIcon.SidebarCollapse;
        shrinkButton.AccessibleName = value ? Localization.Get("Развернуть полный список") : Localization.Get("Свернуть список до названий проектов");
        sidebarTip.SetToolTip(shrinkButton, shrinkButton.AccessibleName);
        if (value && (search.Input.TextLength > 0 || showOnlyAttention))
        {
            IntPtr selected = list.SelectedItem?.Handle ?? IntPtr.Zero;
            showOnlyAttention = false;
            search.Input.Clear();
            Filter(selected);
        }
        if (list.Items.Count > 0) list.TopIndex = Math.Min(topIndex, list.Items.Count - 1);
        list.Invalidate();
        if (value) list.Focus(); else search.Input.Focus();
        if (save) SaveSettings();
    }

    private void SetStripMode(bool value)
    {
        if (!compactMode || settings.CompactLayoutMode != CompactLayout.Horizontal || stripMode == value) return;
        if (value && editMode) SetEditMode(false);
        settings.StripMode = value;
        ApplyCompactGeometry();
        if (value)
        {
            RestoreStripPlacement();
            SaveCurrentStripPlacement();
            list.Focus();
        }
        SaveSettings();
    }

    private void ApplyCompactGeometry()
    {
        bool horizontal = compactMode && settings.CompactLayoutMode == CompactLayout.Horizontal;
        bool nextStrip = horizontal && settings.StripMode;
        if (stripMode && !nextStrip) SaveCurrentStripPlacement();
        if (nextStrip && editMode) SetEditMode(false);
        if (nextStrip && !stripMode && Visible) horizontalHeaderWidth = Width;
        appliedCompactLayout = settings.CompactLayoutMode;
        int right = Right;
        stripMode = nextStrip;
        restoringStripPlacement = true;
        try
        {
            FormBorderStyle = stripMode ? FormBorderStyle.None : FormBorderStyle.Sizable;
            list.HorizontalMode = horizontal;
            MinimumSize = compactMode
                ? new Size(D(stripMode ? 68 : horizontal ? 420 : 230), D(stripMode ? 62 : horizontal ? 174 : 420))
                : new Size(D(540), D(420));
            int targetWidth;
            if (stripMode) targetWidth = settings.StripWidth is int stripWidth ? D(stripWidth) : Width;
            else if (compactMode && horizontal)
                targetWidth = horizontalHeaderWidth > 0 ? horizontalHeaderWidth : D(850);
            else if (compactMode) targetWidth = D(278);
            else targetWidth = Math.Max(expandedWidth, D(540));
            int targetHeight = stripMode ? D(62) : horizontal ? D(174) : Math.Max(expandedHeight, D(420));
            if (Visible || placed)
            {
                Rectangle area = Screen.FromControl(this).WorkingArea;
                Width = Math.Clamp(targetWidth, MinimumSize.Width, area.Width);
                Height = horizontal ? Math.Clamp(targetHeight, MinimumSize.Height, area.Height) : targetHeight;
                Left = Math.Clamp(right - Width, area.Left, Math.Max(area.Left, area.Right - Width));
                Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
            }
            else Size = new Size(targetWidth, targetHeight);
            LayoutControls();
            list.RefreshLayout();
        }
        finally { restoringStripPlacement = false; }
    }

    private void QueueStripPlacement()
    {
        if (!stripMode || restoringStripPlacement || settings.StripPositionLocked || !Visible ||
            WindowState != FormWindowState.Normal) return;
        placementTimer.Stop();
        placementTimer.Start();
    }

    private void SaveCurrentStripPlacement()
    {
        if (!stripMode || restoringStripPlacement || settings.StripPositionLocked || !Visible ||
            WindowState != FormWindowState.Normal) return;
        Screen screen = Screen.FromControl(this);
        settings.StripScreen = screen.DeviceName;
        settings.StripX = Left - screen.WorkingArea.Left;
        settings.StripY = Top - screen.WorkingArea.Top;
        settings.StripWidth = (int)Math.Round(Width * 96f / DeviceDpi);
        try { settings.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keep moving the strip responsive if the settings file is temporarily unavailable.
        }
    }

    private void RestoreStripPlacement()
    {
        if (!stripMode || settings.StripX is not int x || settings.StripY is not int y) return;
        Screen screen = Screen.AllScreens.FirstOrDefault(candidate =>
            string.Equals(candidate.DeviceName, settings.StripScreen, StringComparison.OrdinalIgnoreCase))
            ?? Screen.FromControl(this);
        Rectangle area = screen.WorkingArea;
        restoringStripPlacement = true;
        try
        {
            Left = Math.Clamp(area.Left + x, area.Left, Math.Max(area.Left, area.Right - Width));
            Top = Math.Clamp(area.Top + y, area.Top, Math.Max(area.Top, area.Bottom - Height));
        }
        finally { restoringStripPlacement = false; }
    }

    private void SetStripPositionLocked(bool value)
    {
        if (!stripMode) return;
        if (value)
        {
            SaveCurrentStripPlacement();
            RestoreStripPlacement();
            if (!settings.AlwaysOnTop)
            {
                settings.AlwaysOnTop = true;
                ApplySettings();
            }
        }
        settings.StripPositionLocked = value;
        placementTimer.Stop();
        SaveSettings();
    }

    private void SetEditMode(bool value)
    {
        if (editMode == value) return;
        editMode = value;
        menuPressedIndex = -1;
        editButton.Style = value ? UiButtonStyle.Primary : UiButtonStyle.Ghost;
        editButton.AccessibleName = value ? Localization.Get("Завершить настройку значков") : Localization.Get("Настроить значки проектов");
        sidebarTip.SetToolTip(editButton, editButton.AccessibleName);
        reorderHint.Text = value ? Localization.Get("Значки: нажмите ⋯ у проекта") : Localization.Get("Перетащите строки, чтобы изменить порядок");
        LayoutControls();
        list.RefreshLayout();
        list.Invalidate();
    }

    private ProjectAvatarPreference? GetAvatar(CodeWindow window) =>
        settings.ProjectAvatars.TryGetValue(window.ProjectKey, out ProjectAvatarPreference? preference) &&
        !string.IsNullOrWhiteSpace(preference?.Value) ? preference : null;

    private ContextMenuStrip? ShowAvatarMenu(int index)
    {
        if (index < 0 || index >= list.Items.Count) return null;
        CodeWindow window = list.Items[index];
        list.SelectedIndex = index;
        ProjectAvatarPreference? current = GetAvatar(window);
        var menu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Theme.Text };
        var emoji = new ToolStripMenuItem(Localization.Get("Смайл…")) { Checked = current?.Kind == ProjectAvatarKind.Emoji };
        var initials = new ToolStripMenuItem(Localization.Get("Две буквы…")) { Checked = current?.Kind == ProjectAvatarKind.Initials };
        var reset = new ToolStripMenuItem(Localization.Get("Значок папки (по умолчанию)")) { Enabled = current is not null };
        // Open the modal editor after the menu has finished its click/close cycle.
        // A nested message loop here can dispose the ContextMenuStrip mid-click.
        emoji.Click += (_, _) => BeginInvoke(new Action(() => EditAvatar(window, ProjectAvatarKind.Emoji)));
        initials.Click += (_, _) => BeginInvoke(new Action(() => EditAvatar(window, ProjectAvatarKind.Initials)));
        reset.Click += (_, _) =>
        {
            settings.ProjectAvatars.Remove(window.ProjectKey);
            SaveSettings();
            list.Invalidate();
        };
        menu.Items.AddRange([emoji, initials, new ToolStripSeparator(), reset]);
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        Rectangle row = list.GetItemRectangle(index);
        menu.Show(list, new Point(row.Right - D(42), row.Bottom - D(5)));
        return menu;
    }

    private void EditAvatar(CodeWindow window, ProjectAvatarKind kind)
    {
        string current = GetAvatar(window) is { } preference && preference.Kind == kind ? preference.Value : "";
        using var dialog = new AvatarEditDialog(window.ProjectName, kind, current) { TopMost = TopMost };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        settings.ProjectAvatars[window.ProjectKey] = new ProjectAvatarPreference { Kind = kind, Value = dialog.AvatarValue };
        SaveSettings();
        list.Invalidate();
    }

    private void ApplySettings()
    {
        Theme.SetMode(settings.ThemeMode);
        ApplyTheme();
        TopMost = settings.AlwaysOnTop;
        if (settingsDialog is { IsDisposed: false }) settingsDialog.TopMost = settings.AlwaysOnTop;
        pinButton.Text = settings.AlwaysOnTop ? Localization.Get("Закреплено") : Localization.Get("Поверх окон");
        pinButton.Style = settings.AlwaysOnTop ? UiButtonStyle.Primary : UiButtonStyle.Outline;
        pinButton.AccessibleName = settings.AlwaysOnTop ? Localization.Get("Снять закрепление") : Localization.Get("Закрепить поверх окон");
        PinChanged?.Invoke(this, EventArgs.Empty);
        if (compactMode && appliedCompactLayout != settings.CompactLayoutMode) ApplyCompactGeometry();
        else list.RefreshLayout();
        RefreshWindows();
    }

    private void ApplyTheme()
    {
        Theme.Apply(this);
        if (IsHandleCreated) Native.ApplyThemeFrame(Handle);
        if (settingsDialog is { IsDisposed: false })
        {
            Theme.Apply(settingsDialog);
            if (settingsDialog.IsHandleCreated) Native.ApplyThemeFrame(settingsDialog.Handle);
        }
    }

    private void RefreshWindows()
    {
        IntPtr selected = (list.SelectedItem as CodeWindow)?.Handle ?? IntPtr.Zero;
        var order = settings.ProjectOrder.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select((name, index) => (name, index))
            .ToDictionary(x => x.name, x => x.index, StringComparer.OrdinalIgnoreCase);
        var refreshed = Native.FindCodeWindows()
            .Select((window, index) => (window, index))
            .OrderBy(x => order.GetValueOrDefault(x.window.ProjectKey, int.MaxValue))
            .ThenBy(x => x.index)
            .Select(x => x.window)
            .ToList();
        var previousAttention = windows.ToDictionary(window => window.Handle, window => window.Attention);
        var previousRunning = windows.ToDictionary(window => window.Handle, window => window.ClaudeWasRunning);
        foreach (CodeWindow window in refreshed)
        {
            if (previousAttention.TryGetValue(window.Handle, out AttentionKind attention)) window.Attention = attention;
            if (previousRunning.TryGetValue(window.Handle, out bool running)) window.ClaudeWasRunning = running;
        }
        manuallyMarked.RemoveWhere(handle => refreshed.All(window => window.Handle != handle));
        if (hasRefreshed && refreshed.Count == windows.Count &&
            refreshed.Zip(windows).All(pair => pair.First.Handle == pair.Second.Handle && pair.First.RawTitle == pair.Second.RawTitle))
            return;
        int topIndex = list.Items.Count > 0 ? list.TopIndex : 0;
        windows = refreshed;
        hasRefreshed = true;
        Filter(selected, topIndex);
    }

    private void Filter(IntPtr preserveSelection = default, int preserveTopIndex = 0, bool animateMove = false)
    {
        string query = search.Input.Text.Trim();
        var matching = windows.Where(w => (!showOnlyAttention || NeedsAttention(w)) &&
                                          (w.ProjectName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                                           w.Subtitle.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                                           w.RemoteLabel.Contains(query, StringComparison.CurrentCultureIgnoreCase))).ToArray();
        list.BeginUpdate();
        list.SetItems(matching, animateMove);
        int selected = Array.FindIndex(matching, w => w.Handle == preserveSelection);
        if (matching.Length > 0) list.SelectedIndex = selected >= 0 ? selected : 0;
        if (matching.Length > 0) list.TopIndex = Math.Min(preserveTopIndex, matching.Length - 1);
        list.EndUpdate();
        count.Text = FormatCount(windows.Count);
        empty.Text = windows.Count == 0 ? Localization.Get("Открытых окон VS Code пока нет") :
            showOnlyAttention && windows.All(window => !NeedsAttention(window)) ? Localization.Get("Окон, требующих внимания, нет") :
            Localization.Get("По запросу ничего не найдено");
        empty.Visible = matching.Length == 0;
        empty.BringToFront();
        UpdateAttentionSummary();
        LayoutControls();
    }

    private async void RefreshAttention()
    {
        if (attentionScanRunning || windows.Count == 0 || DateTime.UtcNow < nextAttentionScanUtc) return;
        attentionScanRunning = true;
        IntPtr[] handles = windows.Select(window => window.Handle).ToArray();
        try
        {
            var detected = await Task.Run(() => handles.ToDictionary(handle => handle, AttentionDetector.Observe));
            if (IsDisposed) return;
            bool changed = false;
            foreach (CodeWindow window in windows)
            {
                if (!detected.TryGetValue(window.Handle, out AttentionObservation state)) continue;
                AttentionKind before = window.Attention;
                window.ApplyAttention(state);
                if (window.Attention == before) continue;
                int index = list.Items.IndexOf(window);
                InvalidateRow(index);
                changed = true;
            }
            if (changed)
            {
                if (list.HorizontalMode) list.RefreshLayout();
                if (showOnlyAttention)
                    Filter((list.SelectedItem as CodeWindow)?.Handle ?? IntPtr.Zero, list.Items.Count > 0 ? list.TopIndex : 0);
                else UpdateAttentionSummary();
            }
        }
        catch (Exception)
        {
            // An editor window or its accessibility provider can disappear during a scan.
        }
        finally
        {
            attentionScanRunning = false;
            nextAttentionScanUtc = DateTime.UtcNow.AddSeconds(2);
        }
    }

    private void UpdateAttentionSummary()
    {
        int waiting = windows.Count(NeedsAttention);
        attentionSummary.Text = showOnlyAttention ? Localization.Get("Показать все окна") :
            FormatCount(waiting) + (waiting == 1 ? Localization.Get(" требует внимания") : Localization.Get(" требуют внимания"));
        attentionSummary.Visible = waiting > 0 || showOnlyAttention;
        LayoutControls();
    }

    private void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode is Keys.Up or Keys.Down)
        {
            MoveSelected(e.KeyCode == Keys.Up ? -1 : 1);
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode is Keys.Up or Keys.Down)
        {
            if (list.Items.Count > 0)
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, list.Items.Count - 1);
            e.SuppressKeyPress = true;
        }
        else if (editMode && e.KeyCode is Keys.Apps or Keys.F2)
        {
            ShowAvatarMenu(list.SelectedIndex);
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Enter) { ActivateSelected(); e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.Escape) { Hide(); e.SuppressKeyPress = true; }
    }

    private void ListKeyDown(object? sender, KeyEventArgs e)
    {
        bool backward = e.KeyCode == Keys.Up || list.HorizontalMode && e.KeyCode == Keys.Left;
        bool forward = e.KeyCode == Keys.Down || list.HorizontalMode && e.KeyCode == Keys.Right;
        if (e.Control && (backward || forward))
        {
            MoveSelected(backward ? -1 : 1);
            e.SuppressKeyPress = true;
        }
        else if (backward || forward)
        {
            if (list.Items.Count > 0)
                list.SelectedIndex = Math.Clamp(list.SelectedIndex + (forward ? 1 : -1), 0, list.Items.Count - 1);
            e.SuppressKeyPress = true;
        }
        else if (editMode && e.KeyCode is Keys.Apps or Keys.F2)
        {
            ShowAvatarMenu(list.SelectedIndex);
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Enter) { ActivateSelected(); e.SuppressKeyPress = true; }
        else if (e.KeyCode == Keys.Escape) { Hide(); e.SuppressKeyPress = true; }
    }

    private void ActivateSelected()
    {
        if (list.SelectedItem is not CodeWindow target) return;
        ActivateWindow(target.Handle);
    }

    public IReadOnlyList<CodeWindow> GetTrayWindows()
    {
        RefreshWindows();
        return windows.ToArray();
    }

    public void ActivateWindow(IntPtr handle)
    {
        if (!Native.IsWindow(handle)) { RefreshWindows(); return; }
        CodeWindow? target = windows.FirstOrDefault(window => window.Handle == handle);
        if (target is { Attention: AttentionKind.Completed })
        {
            target.Attention = AttentionKind.None;
            if (list.HorizontalMode) list.RefreshLayout();
            InvalidateRow(list.Items.IndexOf(target));
            if (showOnlyAttention) Filter(handle, list.Items.Count > 0 ? list.TopIndex : 0);
            else UpdateAttentionSummary();
        }
        if (!settings.AlwaysOnTop && !settings.KeepOpenAfterSwitch) Hide();
        if (Native.IsIconic(handle)) Native.ShowWindow(handle, 9);
        Native.SetForegroundWindow(handle);
    }

    private void ListMouseMove(object? sender, MouseEventArgs e)
    {
        int index = list.IndexFromPoint(e.Location);
        SetHoveredIndex(index);
        if (menuPressedIndex >= 0) return;
        if (dragStarted || e.Button != MouseButtons.Left || search.Input.TextLength > 0 || index < 0) return;
        if (Math.Abs(e.X - dragStart.X) < 5 && Math.Abs(e.Y - dragStart.Y) < 5) return;
        int sourceIndex = list.IndexFromPoint(dragStart);
        if (sourceIndex < 0) return;
        CodeWindow item = list.Items[sourceIndex];
        dragStarted = true;
        dragging = true;
        list.BeginDragVisual(sourceIndex);
        try { list.DoDragDrop(item, DragDropEffects.Move); }
        finally { list.EndDragVisual(); dragging = false; }
    }

    private void ListMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            list.Focus();
            dragStart = e.Location;
            dragStarted = false;
            int pressedRow = list.IndexFromPoint(e.Location);
            menuPressedIndex = editMode && IsAvatarMenuHit(e.Location, pressedRow) ? pressedRow : -1;
            return;
        }
        if (e.Button != MouseButtons.Right) return;
        int index = list.IndexFromPoint(e.Location);
        if (stripMode)
        {
            ShowStripMenu(list.PointToScreen(e.Location), index >= 0 ? list.Items[index] : null);
            return;
        }
        if (index < 0) return;
        CodeWindow window = list.Items[index];
        list.SelectedIndex = index;
        var menu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Theme.Text };
        var toggle = new ToolStripMenuItem(manuallyMarked.Contains(window.Handle)
            ? Localization.Get("Снять ручную отметку") : Localization.Get("Отметить: нужен ответ"));
        toggle.Click += (_, _) =>
        {
            if (!manuallyMarked.Add(window.Handle)) manuallyMarked.Remove(window.Handle);
            if (list.HorizontalMode) list.RefreshLayout();
            if (showOnlyAttention) Filter(window.Handle, list.Items.Count > 0 ? list.TopIndex : 0);
            else { InvalidateRow(index); UpdateAttentionSummary(); }
        };
        menu.Items.Add(toggle);
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(list, e.Location);
    }

    private ContextMenuStrip ShowStripMenu(Point screenPoint, CodeWindow? window)
    {
        var menu = new ContextMenuStrip { BackColor = Theme.Surface, ForeColor = Theme.Text,
            Renderer = new TrayMenuRenderer() };
        menu.Items.Add(Localization.Get("Показать шапку и кнопки"), null, (_, _) => SetStripMode(false));
        menu.Items.Add(Localization.Get("Развернуть полный список"), null, (_, _) => SetCompactMode(false));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(settings.StripPositionLocked ? Localization.Get("Разблокировать положение") : Localization.Get("Закрепить здесь"),
            null, (_, _) => SetStripPositionLocked(!settings.StripPositionLocked));
        var topmost = new ToolStripMenuItem(Localization.Get("Поверх остальных окон")) { Checked = settings.AlwaysOnTop };
        topmost.Click += (_, _) => SetAlwaysOnTop(!settings.AlwaysOnTop);
        menu.Items.Add(topmost);
        if (window is not null)
        {
            var mark = new ToolStripMenuItem(manuallyMarked.Contains(window.Handle)
                ? Localization.Get("Снять ручную отметку") : Localization.Get("Отметить: нужен ответ"));
            mark.Click += (_, _) =>
            {
                if (!manuallyMarked.Add(window.Handle)) manuallyMarked.Remove(window.Handle);
                list.RefreshLayout();
                list.Invalidate();
            };
            menu.Items.Add(mark);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Localization.Get("Настройки"), null, (_, _) => ShowSettings());
        menu.Items.Add(Localization.Get("Скрыть в трей"), null, (_, _) => Hide());
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(screenPoint);
        return menu;
    }

    private bool NeedsAttention(CodeWindow window) =>
        window.Attention != AttentionKind.None || manuallyMarked.Contains(window.Handle);

    private int GetHorizontalItemWidth(CodeWindow window)
    {
        if (TinyStrip) return D(48);
        int textWidth = TextRenderer.MeasureText(window.DisplayTitle, projectFont, Size.Empty,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
        int badgeWidth = Math.Min(textWidth, D(220)) + D(settings.CompactShowAvatars ? 34 : 12) + D(14);
        return badgeWidth + D(14) + (NeedsAttention(window) ? D(18) : 0) + (editMode ? D(39) : 0);
    }

    private void SetHoveredIndex(int index)
    {
        list.SetHoveredIndex(index);
        if (index == tooltipIndex) return;
        tooltipIndex = index;
        sidebarTip.SetToolTip(list, TinyStrip && index >= 0 && index < list.Items.Count
            ? list.Items[index].ProjectName : null);
    }

    private void InvalidateRow(int index)
    {
        if (index >= 0 && index < list.Items.Count)
            list.Invalidate(list.GetItemRectangle(index));
    }

    private void ListMouseUp(object? sender, MouseEventArgs e)
    {
        if (menuPressedIndex >= 0)
        {
            int pressedRow = menuPressedIndex;
            menuPressedIndex = -1;
            if (e.Button == MouseButtons.Left && IsAvatarMenuHit(e.Location, pressedRow)) ShowAvatarMenu(pressedRow);
            return;
        }
        if (dragStarted) { dragStarted = false; return; }
        if (e.Button != MouseButtons.Left) return;
        int index = list.IndexFromPoint(e.Location);
        if (index < 0) return;
        list.SelectedIndex = index;
        ActivateSelected();
    }

    private bool IsAvatarMenuHit(Point point, int index)
    {
        if (!editMode || index < 0 || index >= list.Items.Count) return false;
        Rectangle row = list.GetItemRectangle(index);
        return new Rectangle(row.Right - D(41), row.Top, D(41), row.Height).Contains(point);
    }

    private void ListDragOver(object? sender, DragEventArgs e)
    {
        e.Effect = e.Data?.GetDataPresent(typeof(CodeWindow)) == true && search.Input.TextLength == 0
            ? DragDropEffects.Move : DragDropEffects.None;
        if (e.Effect == DragDropEffects.Move)
        {
            if (list.DragSourceIndex < 0 && e.Data?.GetData(typeof(CodeWindow)) is CodeWindow source)
                list.BeginDragVisual(list.Items.FindIndex(item => item.Handle == source.Handle));
            list.UpdateDragVisual(list.PointToClient(new Point(e.X, e.Y)));
        }
        else list.EndDragVisual();
    }

    private void ListDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(typeof(CodeWindow)) is not CodeWindow source) return;
        int displayedInsertion = list.DropInsertionIndex;
        int sourceIndex = windows.FindIndex(w => w.Handle == source.Handle);
        if (sourceIndex < 0 || displayedInsertion < 0 || list.Items.Count == 0) return;
        CodeWindow anchor = list.Items[Math.Min(displayedInsertion, list.Items.Count - 1)];
        int insertionIndex = windows.FindIndex(w => w.Handle == anchor.Handle);
        if (displayedInsertion == list.Items.Count) insertionIndex++;
        if (sourceIndex < insertionIndex) insertionIndex--;
        if (sourceIndex == insertionIndex) return;
        windows.RemoveAt(sourceIndex);
        windows.Insert(Math.Clamp(insertionIndex, 0, windows.Count), source);
        list.EndDragVisual();
        PersistOrder(source.Handle);
    }

    private void MoveSelected(int delta)
    {
        if (search.Input.TextLength > 0 || list.SelectedItem is not CodeWindow selected) return;
        int index = windows.FindIndex(w => w.Handle == selected.Handle);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= windows.Count) return;
        windows.RemoveAt(index);
        windows.Insert(target, selected);
        PersistOrder(selected.Handle);
    }

    private void PersistOrder(IntPtr preserveSelection)
    {
        settings.ProjectOrder = windows.Select(w => w.ProjectKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        SaveSettings();
        Filter(preserveSelection, list.TopIndex, animateMove: true);
    }

    private void SaveSettings()
    {
        try { settings.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, Localization.Get("Не удалось сохранить настройки: ") + ex.Message, Localization.Get("Ошибка"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void DrawWindow(object? sender, WindowDrawEventArgs e)
    {
        if (e.Index < 0) return;
        CodeWindow item = list.Items[e.Index];
        if (compactMode) { DrawProjectBadge(e, item); return; }
        bool selected = e.Selected;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        RectangleF bounds = new(e.Bounds.Left + 2, e.Bounds.Top + 2, e.Bounds.Width - 4, e.Bounds.Height - 4);
        using var path = Theme.Rounded(bounds, 8 * scale);
        bool draggingSource = e.Index == list.DragSourceIndex;
        Color baseColor = draggingSource ? Theme.Surface : selected ? Theme.Selected : Theme.Background;
        using var fill = new SolidBrush(Blend(baseColor, Theme.Surface, selected ? 0 : e.Hover));
        e.Graphics.FillPath(fill, path);
        if (selected || draggingSource)
        {
            using var border = new Pen(draggingSource ? Theme.Text : Theme.Border, 1)
            { DashStyle = draggingSource ? DashStyle.Dash : DashStyle.Solid };
            e.Graphics.DrawPath(border, path);
        }

        int y = e.Bounds.Top;
        int gripX = e.Bounds.Left + D(15);
        using var dot = new SolidBrush(Theme.Muted);
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 2; column++)
                e.Graphics.FillEllipse(dot, gripX + column * D(5), y + D(21) + row * D(5), D(2), D(2));

        ProjectAvatarPainter.Draw(e.Graphics,
            new Rectangle(e.Bounds.Left + D(37), y + D(15), D(30), D(30)), GetAvatar(item));

        int textX = e.Bounds.Left + D(78);
        bool needsAttention = NeedsAttention(item);
        int textWidth = e.Bounds.Width - D(needsAttention ? (editMode ? 146 : 112) : (editMode ? 132 : 94));
        TextRenderer.DrawText(e.Graphics, item.DisplayTitle, projectFont,
            new Rectangle(textX, y + D(8), textWidth, D(22)), Theme.Text,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(e.Graphics, item.DisplaySubtitle, subtitleFont,
            new Rectangle(textX, y + D(30), textWidth, D(20)), Theme.Muted,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
        if (needsAttention)
        {
            int dotCenterX = e.Bounds.Right - D(editMode ? 56 : 22);
            DrawAttentionDot(e.Graphics, dotCenterX, y + e.Bounds.Height / 2, AttentionColor(item));
        }
        if (editMode) DrawAvatarMenuButton(e);
    }

    private void DrawProjectBadge(WindowDrawEventArgs e, CodeWindow item)
    {
        if (TinyStrip) { DrawTinyProjectBadge(e, item); return; }
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int inset = D(7);
        int height = D(32);
        int top = e.Bounds.Top + (e.Bounds.Height - height) / 2;
        bool needsAttention = NeedsAttention(item);
        bool showAvatar = settings.CompactShowAvatars;
        int textWidth = TextRenderer.MeasureText(item.DisplayTitle, projectFont, Size.Empty,
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;
        int leading = D(showAvatar ? 34 : 12);
        int trailing = D(14);
        int badgeWidth = Math.Min(e.Bounds.Width - inset * 2 - (editMode ? D(39) : 0) -
            (needsAttention ? D(18) : 0), textWidth + leading + trailing);
        if (badgeWidth <= D(30)) return;
        RectangleF bounds = new(e.Bounds.Left + inset, top, badgeWidth, height);
        using var path = Theme.Rounded(bounds, height / 2f);
        bool selected = e.Selected;
        bool draggingSource = e.Index == list.DragSourceIndex;
        Color fillColor = selected ? Theme.Accent : Blend(Theme.Surface, Theme.Hover, e.Hover);
        using var fill = new SolidBrush(fillColor);
        using var border = new Pen(selected ? Theme.Accent : draggingSource ? Theme.Text : Theme.Border, 1)
        { DashStyle = draggingSource ? DashStyle.Dash : DashStyle.Solid };
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
        Color textColor = selected ? Theme.Background : Theme.Text;
        if (showAvatar)
            ProjectAvatarPainter.Draw(e.Graphics,
                new Rectangle((int)bounds.Left + D(4), top + D(4), D(24), D(24)), GetAvatar(item));
        int textX = (int)bounds.Left + leading;
        int availableTextWidth = badgeWidth - leading - trailing;
        TextRenderer.DrawText(e.Graphics, item.DisplayTitle, projectFont,
            new Rectangle(textX, top, Math.Max(1, availableTextWidth), height), textColor,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (needsAttention)
            DrawAttentionDot(e.Graphics, (int)bounds.Right + D(10), top + height / 2, AttentionColor(item));
        if (editMode) DrawAvatarMenuButton(e);
    }

    private void DrawTinyProjectBadge(WindowDrawEventArgs e, CodeWindow item)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int height = D(32);
        int top = e.Bounds.Top + (e.Bounds.Height - height) / 2;
        RectangleF bounds = new(e.Bounds.Left + D(3), top, D(36), height);
        using var path = Theme.Rounded(bounds, height / 2f);
        using var fill = new SolidBrush(e.Selected ? Theme.Accent : Blend(Theme.Surface, Theme.Hover, e.Hover));
        using var border = new Pen(e.Selected ? Theme.Accent : Theme.Border, 1);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
        if (settings.CompactShowAvatars)
            ProjectAvatarPainter.Draw(e.Graphics, new Rectangle((int)bounds.Left + D(6), top + D(4), D(24), D(24)),
                GetAvatar(item));
        else
        {
            string name = item.ProjectName;
            var text = new System.Globalization.StringInfo(name);
            string label = text.SubstringByTextElements(0, Math.Min(2, text.LengthInTextElements));
            TextRenderer.DrawText(e.Graphics, label, subtitleFont, Rectangle.Round(bounds),
                e.Selected ? Theme.Background : Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        if (NeedsAttention(item))
            DrawAttentionDot(e.Graphics, e.Bounds.Left + D(37), top + D(6), AttentionColor(item));
    }

    private Color AttentionColor(CodeWindow window) =>
        manuallyMarked.Contains(window.Handle) || window.Attention != AttentionKind.Completed
            ? Theme.AttentionDot : Theme.CompletedDot;

    private void DrawAttentionDot(Graphics graphics, int centerX, int centerY, Color color)
    {
        int diameter = D(8);
        int halo = D(3);
        using var haloBrush = new SolidBrush(Color.FromArgb(48, color));
        using var dotBrush = new SolidBrush(color);
        graphics.FillEllipse(haloBrush, centerX - diameter / 2 - halo, centerY - diameter / 2 - halo,
            diameter + halo * 2, diameter + halo * 2);
        graphics.FillEllipse(dotBrush, centerX - diameter / 2, centerY - diameter / 2, diameter, diameter);
    }

    private void DrawAvatarMenuButton(WindowDrawEventArgs e)
    {
        Rectangle button = new(e.Bounds.Right - D(36),
            e.Bounds.Top + (e.Bounds.Height - D(28)) / 2, D(28), D(28));
        using var path = Theme.Rounded(button, D(7));
        using var fill = new SolidBrush(Blend(Theme.Background, Theme.Surface, .8f + e.Hover * .2f));
        using var border = new Pen(Theme.Border, 1);
        using var dot = new SolidBrush(Theme.Text);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
        int centerY = button.Top + button.Height / 2 - D(1);
        for (int n = -1; n <= 1; n++)
            e.Graphics.FillEllipse(dot, button.Left + button.Width / 2 + n * D(5) - D(1), centerY, D(2), D(2));
    }

    private static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)Math.Round(from.R + (to.R - from.R) * amount),
        (int)Math.Round(from.G + (to.G - from.G) * amount),
        (int)Math.Round(from.B + (to.B - from.B) * amount));

    private void LayoutControls()
    {
        heading.Text = compactMode ? Localization.Get("Проекты") : Localization.Get("Окна VS Code");
        if (stripMode)
        {
            list.SnapHorizontalScroll = TinyStrip;
            foreach (Control control in Controls)
                if (control != list && control != empty) control.Visible = false;
            list.Visible = true;
            list.Bounds = new Rectangle(StripGripWidth, D(4),
                Math.Max(D(1), ClientSize.Width - StripGripWidth - StripResizeWidth), D(52));
            list.ItemHeight = D(42);
            empty.Bounds = list.Bounds;
            return;
        }
        list.SnapHorizontalScroll = false;
        heading.Visible = true;
        shrinkButton.Visible = true;
        editButton.Visible = true;
        stripButton.Visible = false;
        if (compactMode)
        {
            int compactPad = D(16);
            bool horizontal = settings.CompactLayoutMode == CompactLayout.Horizontal;
            heading.Location = new Point(compactPad, D(16));
            shrinkButton.Bounds = new Rectangle(ClientSize.Width - compactPad - D(36), D(14), D(36), D(34));
            settingsButton.Bounds = new Rectangle(shrinkButton.Left - D(42), D(14), D(36), D(34));
            if (horizontal)
            {
                stripButton.Bounds = new Rectangle(settingsButton.Left - D(42), D(14), D(36), D(34));
                stripButton.Visible = true;
            }
            editButton.Bounds = new Rectangle(heading.Right + D(6), D(16), D(29), D(29));
            settingsButton.Visible = settingsButton.Left > editButton.Right + D(5);
            list.Bounds = new Rectangle(D(11), D(61), Math.Max(D(100), ClientSize.Width - D(22)),
                horizontal ? Math.Max(D(55), ClientSize.Height - D(69)) :
                    Math.Max(D(100), ClientSize.Height - D(72)));
            list.ItemHeight = D(42);
            empty.Bounds = new Rectangle(list.Left, list.Top + D(12), list.Width, Math.Max(D(80), list.Height - D(24)));
            description.Visible = false;
            count.Visible = false;
            pinButton.Visible = false;
            refreshButton.Visible = false;
            search.Visible = false;
            section.Visible = false;
            reorderHint.Visible = false;
            attentionSummary.Visible = false;
            footer.Visible = false;
            return;
        }
        description.Visible = true;
        count.Visible = true;
        pinButton.Visible = true;
        refreshButton.Visible = true;
        settingsButton.Visible = true;
        search.Visible = true;
        section.Visible = true;
        footer.Visible = true;
        attentionSummary.Visible = windows.Any(NeedsAttention) || showOnlyAttention;
        int pad = D(24);
        heading.Location = new Point(pad, D(18));
        description.Location = new Point(pad + D(2), D(52));
        int buttonTop = D(22);
        settingsButton.Bounds = new Rectangle(ClientSize.Width - pad - D(38), buttonTop, D(38), D(36));
        refreshButton.Bounds = new Rectangle(settingsButton.Left - D(46), buttonTop, D(38), D(36));
        pinButton.Bounds = new Rectangle(refreshButton.Left - D(134), buttonTop, D(126), D(36));
        shrinkButton.Bounds = new Rectangle(pinButton.Left - D(46), buttonTop, D(38), D(36));
        count.Location = new Point(Math.Max(pad, ClientSize.Width - pad - count.Width), D(69));
        search.Bounds = new Rectangle(pad, D(105), Math.Max(D(100), ClientSize.Width - pad * 2), D(44));
        section.Location = new Point(pad + D(2), D(169));
        editButton.Bounds = new Rectangle(section.Right + D(7), D(161), D(29), D(29));
        reorderHint.Location = new Point(Math.Max(pad, ClientSize.Width - pad - reorderHint.Width), D(171));
        attentionSummary.Location = new Point(Math.Max(pad, ClientSize.Width - pad - attentionSummary.Width), D(171));
        list.Bounds = new Rectangle(pad, D(198), Math.Max(D(100), ClientSize.Width - pad * 2), Math.Max(D(100), ClientSize.Height - D(255)));
        list.ItemHeight = D(60);
        empty.Bounds = new Rectangle(list.Left, list.Top + D(20), list.Width, Math.Max(D(90), list.Height - D(40)));
        footer.Location = new Point(pad + D(2), ClientSize.Height - D(37));
        reorderHint.Visible = !attentionSummary.Visible && reorderHint.Left > editButton.Right + D(16);
    }

    private int D(int value) => (int)Math.Round(value * DeviceDpi / 96f);

    private static string FormatCount(int value)
    {
        if (!Localization.IsRussian) return $"{Localization.Get("Окон")}: {value}";
        int lastTwo = value % 100;
        if (lastTwo is >= 11 and <= 14) return $"{value} окон";
        return (value % 10) switch
        {
            1 => $"{value} окно",
            >= 2 and <= 4 => $"{value} окна",
            _ => $"{value} окон"
        };
    }
}
