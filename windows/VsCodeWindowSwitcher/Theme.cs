using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VsCodeWindowSwitcher;

internal enum ThemeChoice { System, Light, Dark }

internal static class Theme
{
    private static ThemeChoice mode = ThemeChoice.Dark;
    public static bool IsDark { get; private set; } = true;
    public static Color Background => IsDark ? Color.FromArgb(9, 9, 11) : Color.White;
    public static Color Surface => IsDark ? Color.FromArgb(24, 24, 27) : Color.FromArgb(244, 244, 245);
    public static Color Hover => IsDark ? Color.FromArgb(39, 39, 42) : Color.FromArgb(228, 228, 231);
    public static Color Border => IsDark ? Color.FromArgb(63, 63, 70) : Color.FromArgb(212, 212, 216);
    public static Color Text => IsDark ? Color.FromArgb(250, 250, 250) : Color.FromArgb(9, 9, 11);
    public static Color Muted => IsDark ? Color.FromArgb(161, 161, 170) : Color.FromArgb(82, 82, 91);
    public static Color Selected => IsDark ? Color.FromArgb(39, 39, 42) : Color.FromArgb(244, 244, 245);
    public static Color Accent => IsDark ? Color.FromArgb(250, 250, 250) : Color.FromArgb(24, 24, 27);
    public static Color AccentPressed => IsDark ? Color.FromArgb(212, 212, 216) : Color.FromArgb(63, 63, 70);
    public static Color AttentionSurface => IsDark ? Color.FromArgb(69, 45, 17) : Color.FromArgb(255, 247, 237);
    public static Color AttentionBorder => IsDark ? Color.FromArgb(146, 94, 32) : Color.FromArgb(253, 186, 116);
    public static Color AttentionText => IsDark ? Color.FromArgb(253, 186, 116) : Color.FromArgb(154, 52, 18);
    public static Color AttentionDot => IsDark ? Color.FromArgb(96, 165, 250) : Color.FromArgb(37, 99, 235);
    public static Color CompletedDot => IsDark ? Color.FromArgb(250, 204, 21) : Color.FromArgb(202, 138, 4);
    public static readonly Icon AppIcon = CreateAppIcon();

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);

    public static bool SetMode(ThemeChoice choice)
    {
        mode = Enum.IsDefined(choice) ? choice : ThemeChoice.Dark;
        return SyncWithSystem();
    }

    public static bool SyncWithSystem()
    {
        bool dark = mode switch
        {
            ThemeChoice.Light => false,
            ThemeChoice.System => !WindowsUsesLightTheme(),
            _ => true
        };
        if (dark == IsDark) return false;
        IsDark = dark;
        return true;
    }

    private static bool WindowsUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static void Apply(Control root)
    {
        root.BackColor = Background;
        switch (root)
        {
            case Label label:
                label.ForeColor = Equals(label.Tag, "muted") ? Muted : Equals(label.Tag, "attention") ? AttentionText : Text;
                break;
            case TextBox textBox:
                textBox.BackColor = Surface;
                textBox.ForeColor = Text;
                break;
            case ListBox listBox:
                listBox.ForeColor = Text;
                break;
            case Panel panel when Equals(panel.Tag, "separator"):
                panel.BackColor = Border;
                break;
            case UiButton button:
                button.ForeColor = Text;
                break;
        }
        foreach (Control child in root.Controls) Apply(child);
        root.Invalidate();
    }

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        float diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Icon CreateAppIcon()
    {
        using var bitmap = new Bitmap(64, 64);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var background = new SolidBrush(Surface);
            using var border = new Pen(Border, 2);
            using var shape = Rounded(new RectangleF(3, 3, 58, 58), 13);
            g.FillPath(background, shape);
            g.DrawPath(border, shape);
            using var pen = new Pen(Text, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new Point[] { new(19, 27), new(15, 27), new(15, 45), new(40, 45) });
            g.DrawLines(pen, new Point[] { new(25, 19), new(49, 19), new(49, 37), new(44, 37) });
            using var accent = new SolidBrush(Color.FromArgb(115, 174, 255));
            g.FillEllipse(accent, 26, 28, 11, 11);
        }
        IntPtr handle = bitmap.GetHicon();
        try { using var icon = Icon.FromHandle(handle); return (Icon)icon.Clone(); }
        finally { DestroyIcon(handle); }
    }
}

internal enum UiIcon { None, Pin, Settings, Refresh, SidebarCollapse, SidebarExpand, Edit, Strip }
internal enum UiButtonStyle { Outline, Ghost, Primary }

internal sealed class UiButton : Control
{
    private bool hovered;
    private bool pressed;
    private UiButtonStyle style;
    private UiIcon icon;

    public UiButtonStyle Style { get => style; set { style = value; Invalidate(); } }
    public UiIcon IconKind { get => icon; set { icon = value; Invalidate(); } }

    public UiButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold);
        ForeColor = Theme.Text;
        BackColor = Theme.Background;
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        var bounds = new RectangleF(1, 1, Width - 2, Height - 2);
        using var path = Theme.Rounded(bounds, 7 * scale);
        Color fill = style switch
        {
            UiButtonStyle.Primary => pressed ? Theme.AccentPressed : Theme.Accent,
            UiButtonStyle.Ghost => hovered || pressed ? Theme.Hover : Theme.Background,
            _ => hovered || pressed ? Theme.Hover : Theme.Surface
        };
        using var brush = new SolidBrush(fill);
        e.Graphics.FillPath(brush, path);
        if (style == UiButtonStyle.Outline)
        {
            using var border = new Pen(Theme.Border, 1);
            e.Graphics.DrawPath(border, path);
        }
        if (Focused)
        {
            using var focus = new Pen(Theme.Text, 1);
            e.Graphics.DrawPath(focus, path);
        }

        Color ink = style == UiButtonStyle.Primary ? Theme.Background : Theme.Text;
        int iconSize = (int)(16 * scale);
        int textWidth = Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Font).Width;
        int gap = Text.Length == 0 || icon == UiIcon.None ? 0 : (int)(7 * scale);
        int total = textWidth + gap + (icon == UiIcon.None ? 0 : iconSize);
        int x = (Width - total) / 2;
        if (icon != UiIcon.None)
        {
            DrawIcon(e.Graphics, icon, new Rectangle(x, (Height - iconSize) / 2, iconSize, iconSize), ink);
            x += iconSize + gap;
        }
        if (Text.Length > 0)
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(x, 0, Math.Max(0, Width - x), Height), ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    private static void DrawIcon(Graphics g, UiIcon icon, Rectangle r, Color color)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        switch (icon)
        {
            case UiIcon.Pin:
                g.DrawLine(pen, x + w * .35f, y + h * .15f, x + w * .65f, y + h * .15f);
                g.DrawLine(pen, x + w * .4f, y + h * .15f, x + w * .4f, y + h * .48f);
                g.DrawLine(pen, x + w * .6f, y + h * .15f, x + w * .6f, y + h * .48f);
                g.DrawLine(pen, x + w * .25f, y + h * .55f, x + w * .75f, y + h * .55f);
                g.DrawLine(pen, x + w * .5f, y + h * .55f, x + w * .5f, y + h * .9f);
                break;
            case UiIcon.Settings:
                g.DrawEllipse(pen, x + w * .18f, y + h * .18f, w * .64f, h * .64f);
                g.DrawEllipse(pen, x + w * .41f, y + h * .41f, w * .18f, h * .18f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float cx = x + w / 2, cy = y + h / 2;
                    g.DrawLine(pen, cx + (float)Math.Cos(a) * w * .33f, cy + (float)Math.Sin(a) * h * .33f,
                        cx + (float)Math.Cos(a) * w * .48f, cy + (float)Math.Sin(a) * h * .48f);
                }
                break;
            case UiIcon.Refresh:
                g.DrawArc(pen, x + w * .18f, y + h * .18f, w * .64f, h * .64f, 35, 290);
                g.DrawLines(pen, [new PointF(x + w * .8f, y + h * .2f), new PointF(x + w * .8f, y + h * .44f), new PointF(x + w * .57f, y + h * .38f)]);
                break;
            case UiIcon.SidebarCollapse:
            case UiIcon.SidebarExpand:
                g.DrawRectangle(pen, x + w * .1f, y + h * .12f, w * .8f, h * .76f);
                g.DrawLine(pen, x + w * .38f, y + h * .12f, x + w * .38f, y + h * .88f);
                float center = x + w * .66f;
                float tip = icon == UiIcon.SidebarCollapse ? center - w * .12f : center + w * .12f;
                float tail = icon == UiIcon.SidebarCollapse ? center + w * .06f : center - w * .06f;
                g.DrawLines(pen, [new PointF(tail, y + h * .37f), new PointF(tip, y + h * .5f),
                    new PointF(tail, y + h * .63f)]);
                break;
            case UiIcon.Edit:
                g.DrawLines(pen, [new PointF(x + w * .2f, y + h * .72f),
                    new PointF(x + w * .64f, y + h * .28f), new PointF(x + w * .78f, y + h * .42f),
                    new PointF(x + w * .34f, y + h * .86f), new PointF(x + w * .2f, y + h * .86f),
                    new PointF(x + w * .2f, y + h * .72f)]);
                g.DrawLine(pen, x + w * .58f, y + h * .34f, x + w * .72f, y + h * .48f);
                break;
            case UiIcon.Strip:
                g.DrawLine(pen, x + w * .12f, y + h * .42f, x + w * .88f, y + h * .42f);
                g.DrawLine(pen, x + w * .12f, y + h * .7f, x + w * .88f, y + h * .7f);
                g.DrawLine(pen, x + w * .28f, y + h * .12f, x + w * .28f, y + h * .31f);
                g.DrawLine(pen, x + w * .72f, y + h * .12f, x + w * .72f, y + h * .31f);
                break;
        }
    }
}

internal sealed class SearchField : UserControl
{
    public TextBox Input { get; } = new();

    public SearchField()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Background;
        Input.BorderStyle = BorderStyle.None;
        Input.BackColor = Theme.Surface;
        Input.ForeColor = Theme.Text;
        Input.Font = new Font("Segoe UI", 10);
        Input.PlaceholderText = Localization.Get("Поиск по проектам и вкладкам…");
        Input.GotFocus += (_, _) => Invalidate();
        Input.LostFocus += (_, _) => Invalidate();
        Controls.Add(Input);
        Resize += (_, _) => { LayoutInput(); Invalidate(); };
        LayoutInput();
    }

    private void LayoutInput()
    {
        int inset = Math.Max(13, (int)(14 * DeviceDpi / 96f));
        Input.Left = inset;
        Input.Width = Math.Max(20, Width - inset * 2);
        Input.Top = Math.Max(0, (Height - Input.PreferredHeight) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(1, 1, Width - 2, Height - 2), 8 * DeviceDpi / 96f);
        using var fill = new SolidBrush(Theme.Surface);
        using var border = new Pen(Input.Focused ? Theme.Text : Theme.Border, 1);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
    }
}

internal sealed class UiSwitch : Control
{
    private bool isChecked;
    public bool Checked
    {
        get => isChecked;
        set { if (isChecked == value) return; isChecked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }
    public event EventHandler? CheckedChanged;

    public UiSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(44, 25);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.CheckButton;
    }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { Checked = !Checked; e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var track = Theme.Rounded(new RectangleF(1, 1, Width - 2, Height - 2), (Height - 2) / 2f);
        using var trackBrush = new SolidBrush(Checked ? Theme.Text : Theme.Border);
        e.Graphics.FillPath(trackBrush, track);
        if (Focused) { using var ring = new Pen(Theme.Text, 1); e.Graphics.DrawPath(ring, track); }
        int diameter = Height - 8;
        using var thumb = new SolidBrush(Checked ? Theme.Background : Color.White);
        e.Graphics.FillEllipse(thumb, Checked ? Width - diameter - 4 : 4, 4, diameter, diameter);
    }
}
