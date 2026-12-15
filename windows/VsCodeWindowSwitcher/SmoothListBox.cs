using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace VsCodeWindowSwitcher;

internal sealed class WindowDrawEventArgs(Graphics graphics, int index, Rectangle bounds, bool selected, float hover) : EventArgs
{
    public Graphics Graphics { get; } = graphics;
    public int Index { get; } = index;
    public Rectangle Bounds { get; } = bounds;
    public bool Selected { get; } = selected;
    public float Hover { get; } = hover;
}

// Painting the entire viewport into one buffer avoids the native ListBox's
// separate erase/draw cycle when the pointer crosses adjacent owner-drawn rows.
internal sealed class SmoothListBox : ScrollableControl
{
    private readonly System.Windows.Forms.Timer animation = new() { Interval = 16 };
    private readonly Stopwatch moveClock = new();
    private readonly Dictionary<int, float> hover = [];
    private readonly Dictionary<CodeWindow, int> previousPositions = [];
    private int selectedIndex = -1;
    private int hoveredIndex = -1;
    private int itemHeight = 60;
    private bool horizontalMode;
    private int dragSourceIndex = -1;
    private int insertionIndex = -1;
    private float insertionVisualY = float.NaN;
    private Point dragPoint;
    private bool updating;

    public event EventHandler<WindowDrawEventArgs>? DrawItem;
    public List<CodeWindow> Items { get; } = [];
    public CodeWindow? SelectedItem => selectedIndex >= 0 && selectedIndex < Items.Count ? Items[selectedIndex] : null;
    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            int next = Math.Clamp(value, -1, Items.Count - 1);
            if (selectedIndex == next) return;
            int old = selectedIndex;
            selectedIndex = next;
            InvalidateRow(old);
            InvalidateRow(next);
            if (next >= 0) EnsureVisible(next);
        }
    }
    public int ItemHeight
    {
        get => itemHeight;
        set
        {
            if (itemHeight == value) return;
            itemHeight = Math.Max(1, value);
            UpdateExtent();
        }
    }
    public bool HorizontalMode
    {
        get => horizontalMode;
        set
        {
            if (horizontalMode == value) return;
            horizontalMode = value;
            AutoScrollPosition = Point.Empty;
            UpdateExtent();
        }
    }
    public Func<CodeWindow, int>? ItemWidthProvider { get; set; }
    public bool SnapHorizontalScroll { get; set; }
    public int TopIndex
    {
        get
        {
            if (!horizontalMode) return Math.Max(0, -AutoScrollPosition.Y / ItemHeight);
            int offset = -AutoScrollPosition.X;
            for (int i = 0; i < Items.Count; i++)
                if (ItemStart(i) + ItemWidth(i) > offset) return i;
            return Math.Max(0, Items.Count - 1);
        }
        set
        {
            int index = Math.Clamp(value, 0, Math.Max(0, Items.Count - 1));
            AutoScrollPosition = horizontalMode ? new Point(ItemStart(index), 0) : new Point(0, index * ItemHeight);
        }
    }
    public int DropInsertionIndex => insertionIndex;
    public int DragSourceIndex => dragSourceIndex;

    public SmoothListBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        DoubleBuffered = true;
        AutoScroll = true;
        TabStop = true;
        animation.Tick += (_, _) => Animate();
    }

    public void BeginUpdate() => updating = true;

    public void EndUpdate()
    {
        updating = false;
        UpdateExtent();
    }

    public void SetItems(IReadOnlyList<CodeWindow> items, bool animateMove = false)
    {
        previousPositions.Clear();
        if (animateMove)
        {
            for (int i = 0; i < Items.Count; i++) previousPositions[Items[i]] = i;
            moveClock.Restart();
        }
        else moveClock.Reset();
        Items.Clear();
        Items.AddRange(items);
        selectedIndex = -1;
        hover.Clear();
        hoveredIndex = -1;
        if (!updating) UpdateExtent();
        animation.Start();
    }

    public void RefreshLayout() => UpdateExtent();

    public int IndexFromPoint(Point point)
    {
        if (point.X < 0 || point.Y < 0 || point.X >= ClientSize.Width || point.Y >= ClientSize.Height ||
            horizontalMode && point.Y >= ItemHeight) return -1;
        if (horizontalMode)
        {
            int x = point.X - AutoScrollPosition.X;
            int start = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                start += ItemWidth(i);
                if (x < start) return i;
            }
            return -1;
        }
        if (point.X >= RowWidth) return -1;
        int index = (point.Y - AutoScrollPosition.Y) / ItemHeight;
        return index < Items.Count ? index : -1;
    }

    public Rectangle GetItemRectangle(int index) =>
        horizontalMode
            ? new Rectangle(ItemStart(index) + AutoScrollPosition.X, 0, ItemWidth(index), ItemHeight)
            : new Rectangle(0, index * ItemHeight + AutoScrollPosition.Y, RowWidth, ItemHeight);

    public void SetHoveredIndex(int index)
    {
        if (index == hoveredIndex) return;
        int old = hoveredIndex;
        hoveredIndex = index;
        InvalidateRow(old);
        InvalidateRow(index);
        animation.Start();
    }

    public void BeginDragVisual(int sourceIndex)
    {
        dragSourceIndex = sourceIndex;
        insertionIndex = -1;
        insertionVisualY = float.NaN;
        SetHoveredIndex(-1);
        InvalidateRow(sourceIndex);
    }

    public void UpdateDragVisual(Point point)
    {
        Point oldPoint = dragPoint;
        dragPoint = point;
        int index = IndexFromPoint(point);
        int next = index < 0 ? ((horizontalMode ? point.X : point.Y) < 0 ? 0 : Items.Count) :
            index + (horizontalMode
                ? (point.X >= GetItemRectangle(index).Left + ItemWidth(index) / 2 ? 1 : 0)
                : point.Y >= GetItemRectangle(index).Top + ItemHeight / 2 ? 1 : 0);
        if (next != insertionIndex)
        {
            insertionIndex = next;
            if (float.IsNaN(insertionVisualY)) insertionVisualY = InsertionPosition(next);
            animation.Start();
            Invalidate();
        }
        else
        {
            if (horizontalMode)
            {
                Invalidate(new Rectangle(Math.Max(0, oldPoint.X + 8), 0, 40, ItemHeight));
                Invalidate(new Rectangle(Math.Max(0, point.X + 8), 0, 40, ItemHeight));
            }
            else
            {
                Invalidate(new Rectangle(0, Math.Max(0, oldPoint.Y + 8), RowWidth, 40));
                Invalidate(new Rectangle(0, Math.Max(0, point.Y + 8), RowWidth, 40));
            }
        }
    }

    public void EndDragVisual()
    {
        if (dragSourceIndex < 0 && insertionIndex < 0) return;
        dragSourceIndex = -1;
        insertionIndex = -1;
        insertionVisualY = float.NaN;
        Invalidate();
    }

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (horizontalMode)
        {
            if (SnapHorizontalScroll)
            {
                TopIndex += -Math.Sign(e.Delta);
                Invalidate();
                return;
            }
            int target = Math.Clamp(-AutoScrollPosition.X - Math.Sign(e.Delta) * 100,
                0, Math.Max(0, ItemStart(Items.Count) - ClientSize.Width));
            AutoScrollPosition = new Point(target, 0);
        }
        else base.OnMouseWheel(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (updating) return;
        int first = horizontalMode ? 0 : Math.Max(0, -AutoScrollPosition.Y / ItemHeight - 1);
        int last = horizontalMode ? Items.Count - 1 :
            Math.Min(Items.Count - 1, first + ClientSize.Height / ItemHeight + 3);
        float moveProgress = moveClock.IsRunning ? Math.Min(1f, (float)moveClock.Elapsed.TotalMilliseconds / 230f) : 1f;
        float eased = 1f - MathF.Pow(1f - moveProgress, 3f);
        int moving = -1;
        for (int i = first; i <= last; i++)
        {
            if (moveClock.IsRunning && previousPositions.TryGetValue(Items[i], out int prior) && prior != i &&
                Math.Abs(prior - i) > 1) { moving = i; continue; }
            PaintRow(e.Graphics, i, eased);
        }
        if (moving >= 0) PaintRow(e.Graphics, moving, eased);
        if (insertionIndex >= 0 && dragSourceIndex >= 0) DrawDragCue(e.Graphics);
    }

    private void PaintRow(Graphics graphics, int index, float progress)
    {
        Rectangle bounds = GetItemRectangle(index);
        if (moveClock.IsRunning && previousPositions.TryGetValue(Items[index], out int oldIndex))
        {
            int distance = horizontalMode ? ItemStart(oldIndex) - ItemStart(index) : (oldIndex - index) * ItemHeight;
            int offset = (int)Math.Round(distance * (1f - progress));
            bounds.Offset(horizontalMode ? offset : 0, horizontalMode ? 0 : offset);
        }
        if (bounds.Right < 0 || bounds.Left > ClientSize.Width || bounds.Bottom < 0 || bounds.Top > ClientSize.Height) return;
        DrawItem?.Invoke(this, new WindowDrawEventArgs(graphics, index, bounds,
            index == selectedIndex, hover.GetValueOrDefault(index)));
    }

    private void DrawDragCue(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (horizontalMode)
        {
            if (dragSourceIndex < Items.Count)
            {
                string draggedLabel = Items[dragSourceIndex].ProjectName;
                int ghostWidth = Math.Min(ClientSize.Width - 20,
                    Math.Max(100, TextRenderer.MeasureText(draggedLabel, Font).Width + 26));
                int ghostX = Math.Clamp(dragPoint.X + 12, 5, Math.Max(5, ClientSize.Width - ghostWidth - 5));
                using var ghostPath = Theme.Rounded(new RectangleF(ghostX, 5, ghostWidth, 31), 8);
                using var ghostFill = new SolidBrush(Theme.IsDark ? Color.FromArgb(50, 50, 54) : Color.White);
                using var ghostBorder = new Pen(Theme.Border);
                graphics.FillPath(ghostFill, ghostPath);
                graphics.DrawPath(ghostBorder, ghostPath);
                TextRenderer.DrawText(graphics, draggedLabel, Font,
                    new Rectangle(ghostX + 10, 6, ghostWidth - 20, 28), Theme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            int cueX = Math.Clamp((int)Math.Round(insertionVisualY), 3, Math.Max(3, ClientSize.Width - 3));
            using var cueLine = new Pen(Theme.IsDark ? Color.White : Color.FromArgb(24, 24, 27), 2.5f);
            graphics.DrawLine(cueLine, cueX, 5, cueX, ItemHeight - 5);
            using var cueMarker = new SolidBrush(cueLine.Color);
            graphics.FillEllipse(cueMarker, cueX - 4, 1, 8, 8);
            graphics.FillEllipse(cueMarker, cueX - 4, ItemHeight - 9, 8, 8);
            return;
        }
        int y = (int)Math.Round(insertionVisualY);
        y = Math.Clamp(y, 3, Math.Max(3, ClientSize.Height - 3));
        using var line = new Pen(Theme.IsDark ? Color.White : Color.FromArgb(24, 24, 27), 2.5f);
        graphics.DrawLine(line, 9, y, RowWidth - 9, y);
        using var marker = new SolidBrush(line.Color);
        graphics.FillEllipse(marker, 5, y - 4, 8, 8);
        graphics.FillEllipse(marker, RowWidth - 13, y - 4, 8, 8);

        if (dragSourceIndex >= Items.Count) return;
        string label = Items[dragSourceIndex].ProjectName;
        int width = Math.Min(RowWidth - 30, Math.Max(130, TextRenderer.MeasureText(label, Font).Width + 28));
        int x = Math.Clamp(dragPoint.X + 16, 7, Math.Max(7, RowWidth - width - 7));
        int top = Math.Clamp(dragPoint.Y + 12, 5, Math.Max(5, ClientSize.Height - 37));
        using var chip = Theme.Rounded(new RectangleF(x, top, width, 32), 7);
        using var fill = new SolidBrush(Theme.IsDark ? Color.FromArgb(50, 50, 54) : Color.White);
        using var border = new Pen(Theme.Border);
        graphics.FillPath(fill, chip);
        graphics.DrawPath(border, chip);
        TextRenderer.DrawText(graphics, label, Font, new Rectangle(x + 11, top + 2, width - 22, 28), Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void Animate()
    {
        bool active = false;
        foreach (int index in hover.Keys.Append(hoveredIndex).Where(i => i >= 0).Distinct().ToArray())
        {
            float value = hover.GetValueOrDefault(index);
            float target = index == hoveredIndex ? 1f : 0f;
            value += (target - value) * .27f;
            if (Math.Abs(target - value) < .025f) value = target;
            if (value == 0) hover.Remove(index); else hover[index] = value;
            if (value != target) active = true;
            InvalidateRow(index);
        }
        if (moveClock.IsRunning)
        {
            if (moveClock.ElapsedMilliseconds >= 230) { moveClock.Reset(); previousPositions.Clear(); }
            else { active = true; Invalidate(); }
        }
        if (insertionIndex >= 0)
        {
            float target = InsertionPosition(insertionIndex);
            insertionVisualY += (target - insertionVisualY) * .34f;
            if (Math.Abs(target - insertionVisualY) < .6f) insertionVisualY = target;
            if (insertionVisualY != target) { active = true; Invalidate(); }
        }
        if (!active) animation.Stop();
    }

    private void EnsureVisible(int index)
    {
        Rectangle row = GetItemRectangle(index);
        if (horizontalMode)
        {
            if (row.Left < 0) AutoScrollPosition = new Point(ItemStart(index), 0);
            else if (row.Right > ClientSize.Width)
                AutoScrollPosition = new Point(ItemWidth(index) >= ClientSize.Width
                    ? ItemStart(index) : ItemStart(index) + ItemWidth(index) - ClientSize.Width, 0);
            return;
        }
        if (row.Top < 0) AutoScrollPosition = new Point(0, index * ItemHeight);
        else if (row.Bottom > ClientSize.Height)
            AutoScrollPosition = new Point(0, (index + 1) * ItemHeight - ClientSize.Height);
    }

    private void UpdateExtent()
    {
        AutoScrollMinSize = horizontalMode ? new Size(ItemStart(Items.Count), 0) :
            new Size(0, Items.Count * ItemHeight);
        Invalidate();
    }

    private int ItemWidth(int index) => index < 0 || index >= Items.Count ? 0 :
        Math.Max(1, ItemWidthProvider?.Invoke(Items[index]) ?? 180);

    private int ItemStart(int index)
    {
        int start = 0;
        for (int i = 0; i < index && i < Items.Count; i++) start += ItemWidth(i);
        return start;
    }

    private int InsertionPosition(int index) => horizontalMode ?
        ItemStart(index) + AutoScrollPosition.X : index * ItemHeight + AutoScrollPosition.Y;

    private void InvalidateRow(int index)
    {
        if (index >= 0 && index < Items.Count) Invalidate(GetItemRectangle(index));
    }

    private int RowWidth => Math.Max(0, ClientSize.Width - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));

    protected override void Dispose(bool disposing)
    {
        if (disposing) animation.Dispose();
        base.Dispose(disposing);
    }
}
