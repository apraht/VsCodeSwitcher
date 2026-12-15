using System.Drawing.Drawing2D;
using System.Globalization;

namespace VsCodeWindowSwitcher;

internal enum ProjectAvatarKind { Emoji, Initials }

internal sealed class ProjectAvatarPreference
{
    public ProjectAvatarKind Kind { get; set; }
    public string Value { get; set; } = "";
}

internal static class ProjectAvatarPainter
{
    private static readonly Font[] EmojiFonts = Enumerable.Range(0, 19)
        .Select(index => new Font("Segoe UI Emoji", 14f - index * .5f)).ToArray();
    private static readonly Font[] InitialsFonts = Enumerable.Range(0, 10)
        .Select(index => new Font("Segoe UI Semibold", 9.5f - index * .5f, FontStyle.Bold)).ToArray();
    private const TextFormatFlags AvatarTextFlags = TextFormatFlags.HorizontalCenter |
        TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    public static void Draw(Graphics graphics, Rectangle bounds, ProjectAvatarPreference? preference)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(bounds.X + .5f, bounds.Y + .5f,
            bounds.Width - 1, bounds.Height - 1), bounds.Height / 2f);
        using var fill = new SolidBrush(Theme.Surface);
        using var border = new Pen(Theme.Border, 1);
        graphics.FillPath(fill, path);
        graphics.DrawPath(border, path);

        if (preference is { Value.Length: > 0 })
        {
            Rectangle textBounds = Rectangle.Inflate(bounds, -Math.Max(2, bounds.Width / 8),
                -Math.Max(2, bounds.Height / 8));
            Font[] fonts = preference.Kind == ProjectAvatarKind.Emoji ? EmojiFonts : InitialsFonts;
            Font fitted = fonts.FirstOrDefault(font =>
            {
                Size measured = TextRenderer.MeasureText(graphics, preference.Value, font,
                    Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                return measured.Width <= textBounds.Width && measured.Height <= textBounds.Height;
            }) ?? fonts[^1];
            TextRenderer.DrawText(graphics, preference.Value, fitted, textBounds, Theme.Text, AvatarTextFlags);
            return;
        }

        float x = bounds.X + bounds.Width * .23f;
        float y = bounds.Y + bounds.Height * .33f;
        float width = bounds.Width * .54f;
        float height = bounds.Height * .37f;
        using var folder = new Pen(Theme.Muted, 1.4f) { LineJoin = LineJoin.Round };
        graphics.DrawLines(folder, [
            new PointF(x, y + height), new PointF(x, y),
            new PointF(x + width * .3f, y), new PointF(x + width * .44f, y + height * .22f),
            new PointF(x + width, y + height * .22f), new PointF(x + width, y + height),
            new PointF(x, y + height)
        ]);
    }
}

internal sealed class AvatarEditDialog : Form
{
    private readonly ProjectAvatarKind kind;
    private readonly SearchField input = new();
    private readonly Label error = new();
    private readonly Panel preview = new();
    private readonly UiButton saveButton = new();
    private readonly UiButton cancelButton = new();

    public string AvatarValue { get; private set; } = "";

    public AvatarEditDialog(string projectName, ProjectAvatarKind kind, string currentValue)
    {
        this.kind = kind;
        Text = kind == ProjectAvatarKind.Emoji ? Localization.Get("Смайл проекта") : Localization.Get("Буквы проекта");
        Icon = Theme.AppIcon;
        ClientSize = new Size(390, 220);
        MinimumSize = MaximumSize = Size;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        KeyPreview = true;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9);

        preview.Bounds = new Rectangle(22, 21, 34, 34);
        preview.BackColor = Theme.Background;
        preview.Paint += (_, e) => ProjectAvatarPainter.Draw(e.Graphics,
            new Rectangle(1, 1, preview.Width - 2, preview.Height - 2),
            string.IsNullOrWhiteSpace(input.Input.Text) ? null :
                new ProjectAvatarPreference { Kind = kind, Value = input.Input.Text });

        var project = new Label
        {
            Text = projectName, Font = new Font("Segoe UI Semibold", 11, FontStyle.Bold),
            Location = new Point(68, 23), Size = new Size(286, 28),
            ForeColor = Theme.Text, AutoEllipsis = true
        };
        var instruction = new Label
        {
            Text = kind == ProjectAvatarKind.Emoji ? Localization.Get("Введите один смайл") : Localization.Get("Введите две буквы"),
            Location = new Point(22, 67), Size = new Size(330, 20), ForeColor = Theme.Muted,
            Tag = "muted"
        };
        input.Bounds = new Rectangle(22, 90, 344, 42);
        input.Input.MaxLength = kind == ProjectAvatarKind.Emoji ? 20 : 2;
        input.Input.PlaceholderText = kind == ProjectAvatarKind.Emoji ? Localization.Get("Например, 🚀") : Localization.Get("Например, TG");
        input.Input.Text = currentValue;
        input.Input.TextChanged += (_, _) => { error.Text = ""; preview.Invalidate(); };
        input.Input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Save(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.SuppressKeyPress = true; }
        };

        error.Location = new Point(24, 138);
        error.Size = new Size(338, 20);
        error.ForeColor = Theme.AttentionText;

        cancelButton.Text = Localization.Get("Отмена");
        cancelButton.Style = UiButtonStyle.Outline;
        cancelButton.Bounds = new Rectangle(188, 165, 85, 34);
        cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        saveButton.Text = Localization.Get("Сохранить");
        saveButton.Style = UiButtonStyle.Primary;
        saveButton.Bounds = new Rectangle(281, 165, 85, 34);
        saveButton.Click += (_, _) => Save();

        Controls.AddRange([preview, project, instruction, input, error, cancelButton, saveButton]);
        Shown += (_, _) => input.Input.Focus();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.ApplyThemeFrame(Handle);
    }

    private void Save()
    {
        string value = input.Input.Text.Trim();
        bool valid = kind == ProjectAvatarKind.Emoji
            ? value.Length > 0 && new StringInfo(value).LengthInTextElements == 1
            : value.Length == 2 && value.All(char.IsLetter);
        if (!valid)
        {
            error.Text = kind == ProjectAvatarKind.Emoji
                ? Localization.Get("Нужен один смайл или символ.") : Localization.Get("Нужны ровно две буквы.");
            input.Input.Focus();
            return;
        }
        AvatarValue = kind == ProjectAvatarKind.Initials ? value.ToUpperInvariant() : value;
        DialogResult = DialogResult.OK;
        Close();
    }
}
