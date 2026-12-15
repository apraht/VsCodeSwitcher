namespace VsCodeWindowSwitcher;

internal sealed class SettingsForm : Form
{
    private readonly AppSettings settings;
    private readonly Action applyChanges;

    public SettingsForm(AppSettings settings, Action applyChanges)
    {
        this.settings = settings;
        this.applyChanges = applyChanges;

        Text = Localization.Get("Настройки");
        ClientSize = new Size(520, 740);
        MinimumSize = MaximumSize = Size;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9);
        Icon = Theme.AppIcon;

        var heading = new Label
        {
            Text = Localization.Get("Настройки"),
            Font = new Font("Segoe UI Semibold", 18, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(24, 20)
        };
        var intro = new Label
        {
            Text = Localization.Get("Поведение окна и запуск приложения"),
            Tag = "muted",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(26, 58)
        };
        Controls.AddRange([heading, intro]);

        AddSettingRow(95, Localization.Get("Поверх остальных окон"), Localization.Get("Список остаётся видимым при переходе в VS Code"), settings.AlwaysOnTop,
            value => { settings.AlwaysOnTop = value; SaveAndApply(); });
        AddSettingRow(167, Localization.Get("Не скрывать после выбора"), Localization.Get("Оставлять список открытым после переключения"), settings.KeepOpenAfterSwitch,
            value => { settings.KeepOpenAfterSwitch = value; SaveAndApply(); });
        bool startsWithWindows;
        try { startsWithWindows = AppSettings.StartsWithWindows; }
        catch { startsWithWindows = false; }
        AddSettingRow(239, Localization.Get("Запускать вместе с Windows"), Localization.Get("Открывать утилиту при входе в систему"), startsWithWindows,
            value =>
            {
                try { AppSettings.StartsWithWindows = value; }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
                {
                    MessageBox.Show(this, Localization.Get("Не удалось изменить автозапуск: ") + ex.Message, Localization.Get("Ошибка"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            });
        AddSettingRow(311, Localization.Get("Аватары в мини-виде"), Localization.Get("Выключено — только бейджи с названиями проектов"),
            settings.CompactShowAvatars,
            value => { settings.CompactShowAvatars = value; SaveAndApply(); });

        var layoutTitle = new Label
        {
            Text = Localization.Get("Формат мини-панели"),
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(25, 387)
        };
        Controls.Add(layoutTitle);
        AddLayoutButton(Localization.Get("Вертикально"), CompactLayout.Vertical, 24);
        AddLayoutButton(Localization.Get("Горизонтально"), CompactLayout.Horizontal, 264);

        var themeTitle = new Label
        {
            Text = Localization.Get("Тема оформления"),
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(25, 477)
        };
        var themeDescription = new Label
        {
            Text = Localization.Get("Системная тема следует настройкам Windows"),
            Tag = "muted",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(26, 501)
        };
        Controls.AddRange([themeTitle, themeDescription]);
        AddThemeButton(Localization.Get("Системная"), ThemeChoice.System, 24, 150);
        AddThemeButton(Localization.Get("Светлая"), ThemeChoice.Light, 184, 150);
        AddThemeButton(Localization.Get("Тёмная"), ThemeChoice.Dark, 344, 152);

        var languageLabel = new Label { Text = Localization.Get("Язык"), AutoSize = true, Location = new Point(25, 574), ForeColor = Theme.Text };
        var language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(190, 570, 306, 30), MaxDropDownItems = 16 };
        language.Items.Add(new LanguageOption("system", Localization.Get("Системный язык")));
        foreach (var item in Localization.Languages) language.Items.Add(item);
        int selectedLanguage = Array.FindIndex(Localization.Languages, item => item.Code == settings.Language);
        language.SelectedIndex = selectedLanguage + 1;
        var languageHint = new Label { Text = Localization.Get("Перезапустите приложение, чтобы применить язык."), ForeColor = Theme.Muted, AutoSize = true, Location = new Point(25, 610) };
        language.SelectedIndexChanged += (_, _) =>
        {
            if (language.SelectedItem is not LanguageOption option) return;
            settings.Language = option.Code;
            SaveAndApply();
            languageHint.Text = Localization.Get("Перезапустите приложение, чтобы применить язык.");
        };
        Controls.AddRange([languageLabel, language, languageHint]);

        var reset = new UiButton { Text = Localization.Get("Сбросить порядок"), Style = UiButtonStyle.Outline, Bounds = new Rectangle(24, 676, 168, 38) };
        reset.Click += (_, _) =>
        {
            settings.ProjectOrder.Clear();
            SaveAndApply();
        };
        var done = new UiButton { Text = Localization.Get("Готово"), Style = UiButtonStyle.Primary, Bounds = new Rectangle(396, 676, 100, 38) };
        done.Click += (_, _) => Close();
        Controls.AddRange([reset, done]);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.ApplyThemeFrame(Handle);
    }

    private void AddThemeButton(string text, ThemeChoice choice, int left, int width)
    {
        var button = new UiButton
        {
            Text = text,
            Tag = choice,
            Style = settings.ThemeMode == choice ? UiButtonStyle.Primary : UiButtonStyle.Outline,
            Bounds = new Rectangle(left, 528, width, 36),
            AccessibleName = $"{Localization.Get("Тема")}: {text}"
        };
        button.Click += (_, _) =>
        {
            if (settings.ThemeMode == choice) return;
            settings.ThemeMode = choice;
            foreach (UiButton option in Controls.OfType<UiButton>().Where(control => control.Tag is ThemeChoice))
                option.Style = Equals(option.Tag, choice) ? UiButtonStyle.Primary : UiButtonStyle.Outline;
            SaveAndApply();
        };
        Controls.Add(button);
    }

    private void AddLayoutButton(string text, CompactLayout choice, int left)
    {
        var button = new UiButton
        {
            Text = text,
            Tag = choice,
            Style = settings.CompactLayoutMode == choice ? UiButtonStyle.Primary : UiButtonStyle.Outline,
            Bounds = new Rectangle(left, 416, 232, 36),
            AccessibleName = $"{Localization.Get("Формат мини-панели")}: {text}"
        };
        button.Click += (_, _) =>
        {
            if (settings.CompactLayoutMode == choice) return;
            settings.CompactLayoutMode = choice;
            foreach (UiButton option in Controls.OfType<UiButton>().Where(control => control.Tag is CompactLayout))
                option.Style = Equals(option.Tag, choice) ? UiButtonStyle.Primary : UiButtonStyle.Outline;
            SaveAndApply();
        };
        Controls.Add(button);
    }

    private void AddSettingRow(int top, string title, string description, bool initial, Action<bool> onChange)
    {
        var titleLabel = new Label
        {
            Text = title,
            ForeColor = Theme.Text,
            Font = new Font("Segoe UI Semibold", 10, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(25, top + 4)
        };
        var descriptionLabel = new Label
        {
            Text = description,
            Tag = "muted",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(26, top + 28)
        };
        var toggle = new UiSwitch
        {
            Checked = initial,
            Location = new Point(450, top + 10),
            AccessibleName = title
        };
        toggle.CheckedChanged += (_, _) => onChange(toggle.Checked);
        titleLabel.Click += (_, _) => toggle.Checked = !toggle.Checked;
        descriptionLabel.Click += (_, _) => toggle.Checked = !toggle.Checked;
        Controls.AddRange([titleLabel, descriptionLabel, toggle]);
        if (top <= 311)
        {
            var line = new Panel { Tag = "separator", BackColor = Theme.Border, Bounds = new Rectangle(24, top + 64, 472, 1) };
            Controls.Add(line);
        }
    }

    private void SaveAndApply()
    {
        try { settings.Save(); applyChanges(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, Localization.Get("Не удалось сохранить настройки: ") + ex.Message, Localization.Get("Ошибка"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
