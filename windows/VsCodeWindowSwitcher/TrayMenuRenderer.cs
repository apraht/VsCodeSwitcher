using System.Drawing.Drawing2D;

namespace VsCodeWindowSwitcher;

internal sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
{
    public TrayMenuRenderer() { RoundedEdges = false; }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var background = new SolidBrush(Theme.Surface);
        e.Graphics.FillRectangle(background, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var border = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(border, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(3, 2, e.Item.Width - 6, e.Item.Height - 4), 6);
        using var hover = new SolidBrush(Theme.Hover);
        e.Graphics.FillPath(hover, path);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var border = new Pen(Theme.Border);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(border, 8, y, e.Item.Width - 8, y);
    }
}
