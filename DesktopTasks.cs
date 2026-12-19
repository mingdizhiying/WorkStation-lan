using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Linq;

internal sealed class DesktopTasks : Form
{
    private const int CardWidth = 276;
    private const int HeaderHeight = 30;
    private const int RowHeight = 57;
    private const int VisibleRows = 4;
    private readonly TaskStore store;
    private readonly Action<XElement> openTask;
    private XElement[] tasks = new XElement[0];
    private const int FooterHeight = 32;
    private const int TabsPerPage = 3;
    private const int TabWidth = 76;
    private int firstRow;
    private string currentTab;
    private string[] tabs;
    private int tabStart;
    private string expanded;
    private int detailScroll, maxScroll, footerTop;
    private Rectangle detailBounds;
    private readonly Rectangle[] rows = new Rectangle[VisibleRows];
    private readonly bool[] clipped = new bool[VisibleRows];
    private float scale = 1;

    internal DesktopTasks(TaskStore store, Action<XElement> openTask)
    {
        Icon = AppIcon.Value;
        this.store = store;
        this.openTask = openTask;
        Text = "桌面待办";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Point? saved = store.WidgetLocation;
        Location = saved.HasValue && Screen.AllScreens.Any(screen =>
            screen.WorkingArea.IntersectsWith(new Rectangle(saved.Value, new Size(80, 24))))
            ? saved.Value : new Point(Math.Max(area.Left, area.Right - CardWidth - 20), area.Top + 20);
        store.Changed += RefreshCard;
        RefreshCard();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x80000 | 0x80; // WS_EX_LAYERED | WS_EX_TOOLWINDOW
            return parameters;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    private void RefreshCard()
    {
        tabs = new string[] { null }.Concat(store.Tabs).ToArray();
        tasks = store.InTab(currentTab);
        Collapse();
        firstRow = Math.Min(firstRow, Math.Max(0, tasks.Length - VisibleRows));
        if (Visible) RenderCard();
    }

    private void RenderCard()
    {
        uint dpi = GetDpiForWindow(Handle);
        scale = (dpi == 0 ? 1 : dpi / 96f) * store.WidgetZoom / 100f;
        using (Bitmap card = DrawCard())
        {
            Point position = store.WidgetLocation ?? Location;
            if (!Screen.AllScreens.Any(screen => screen.WorkingArea.Contains(position))) position = Location;
            Size size = card.Size;
            Rectangle area = Screen.FromPoint(position).WorkingArea;
            position.X = Math.Max(area.Left, Math.Min(position.X, area.Right - size.Width));
            position.Y = Math.Max(area.Top, Math.Min(position.Y, area.Bottom - size.Height));
            if (Location != position) Location = position;
            if (Size != size) Size = size;
            Point origin = Point.Empty;
            var blend = new BlendFunction { Opacity = 255, AlphaFormat = 1 };
            IntPtr memory = CreateCompatibleDC(IntPtr.Zero);
            if (memory == IntPtr.Zero) return;
            IntPtr bitmap = IntPtr.Zero;
            IntPtr previous = IntPtr.Zero;
            try
            {
                bitmap = card.GetHbitmap(Color.FromArgb(0));
                previous = SelectObject(memory, bitmap);
                if (previous != IntPtr.Zero && previous != new IntPtr(-1))
                    UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref size,
                        memory, ref origin, 0, ref blend, 2);
            }
            finally
            {
                if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(memory, previous);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                DeleteDC(memory);
            }
        }
    }

    private void Collapse()
    {
        expanded = null;
        detailScroll = maxScroll = 0;
        detailBounds = Rectangle.Empty;
    }

    private string LayoutRows(int rowCount, Font body)
    {
        string detail = null;
        int top = HeaderHeight;
        Array.Clear(rows, 0, rows.Length);
        detailBounds = Rectangle.Empty;
        using (var sample = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(sample))
        {
            g.ScaleTransform(scale, scale);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            for (int i = 0; i < rowCount; i++)
            {
                rows[i] = new Rectangle(1, top + 4, CardWidth - 2, RowHeight - 5);
                top += RowHeight;
                if (tasks.Length == 0) continue;
                XElement task = tasks[firstRow + i];
                clipped[i] = TaskCard.Clipped(g, task, rows[i].Width);
                if (!clipped[i] || (string)task.Attribute("id") != expanded) continue;
                detail = TaskCard.Caption(task) + "\n" + ((string)task.Attribute("notes") ?? "").TrimEnd();
                int textHeight = (int)Math.Ceiling(g.MeasureString(detail, body, CardWidth - 34).Height) + 4;
                int available = (int)(Screen.FromPoint(Location).WorkingArea.Height / scale)
                    - HeaderHeight - rowCount * RowHeight - FooterHeight - 26;
                int visible = Math.Min(textHeight, Math.Max(36, Math.Min(180, available)));
                maxScroll = textHeight - visible;
                detailScroll = Math.Min(detailScroll, maxScroll);
                detailBounds = new Rectangle(1, top, CardWidth - 2, visible + 12);
                top += detailBounds.Height;
            }
        }
        footerTop = top + 4;
        return detail;
    }

    private void DrawTabs(Graphics g, Font font, StringFormat format, Brush background, Brush muted)
    {
        g.FillRectangle(background, 1, footerTop, CardWidth - 2, FooterHeight);
        format.Alignment = StringAlignment.Center;
        if (tabStart > 0)
            g.DrawString("◀", font, muted, new RectangleF(0, footerTop, 24, FooterHeight), format);
        if (tabStart + TabsPerPage < tabs.Length)
            g.DrawString("▶", font, muted, new RectangleF(CardWidth - 24, footerTop, 24, FooterHeight), format);
        for (int i = 0; i < TabsPerPage && i + tabStart < tabs.Length; i++)
        {
            string id = tabs[tabStart + i];
            int x = 24 + i * TabWidth;
            if (id == currentTab)
                g.FillRectangle(Brushes.LightSkyBlue, x + 10, footerTop + FooterHeight - 3, TabWidth - 20, 2);
            g.DrawString(store.TabName(id), font, id == currentTab ? Brushes.White : muted,
                new RectangleF(x, footerTop, TabWidth, FooterHeight), format);
        }
    }

    private Bitmap DrawCard()
    {
        int rowCount = Math.Max(1, Math.Min(VisibleRows, tasks.Length));
        using (var body = new Font("Microsoft YaHei UI", 12, GraphicsUnit.Pixel))
        {
            string detail = LayoutRows(rowCount, body);
            return PaintCard(rowCount, body, detail);
        }
    }

    private Bitmap PaintCard(int rowCount, Font rowFont, string detail)
    {
        int height = footerTop + FooterHeight + 2;
        var card = new Bitmap((int)Math.Ceiling(CardWidth * scale), (int)Math.Ceiling(height * scale),
            PixelFormat.Format32bppPArgb);
        using (Graphics graphics = Graphics.FromImage(card))
        using (var background = new LinearGradientBrush(new Rectangle(0, 0, CardWidth, height),
            Color.FromArgb(214, 32, 40, 53), Color.FromArgb(198, 22, 28, 38), 90f))
        using (var outline = new Pen(Color.FromArgb(78, 220, 230, 246)))
        using (var muted = new SolidBrush(Color.FromArgb(213, 220, 232)))
        using (var titleFont = new Font("Microsoft YaHei UI", 12, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
        using (var shape = new GraphicsPath())
        {
            graphics.ScaleTransform(scale, scale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            const int diameter = 20;
            int panelHeight = tasks.Length == 0 ? footerTop : HeaderHeight;
            shape.AddArc(1, 1, diameter, diameter, 180, 90);
            shape.AddArc(CardWidth - diameter - 1, 1, diameter, diameter, 270, 90);
            shape.AddArc(CardWidth - diameter - 1, panelHeight - diameter - 1, diameter, diameter, 0, 90);
            shape.AddArc(1, panelHeight - diameter - 1, diameter, diameter, 90, 90);
            shape.CloseFigure();
            graphics.FillPath(background, shape);
            graphics.DrawPath(outline, shape);
            graphics.DrawString("待办", titleFont, Brushes.White, new RectangleF(13, 0, 85, HeaderHeight), format);
            string count = tasks.Length > VisibleRows
                ? (firstRow + 1) + "–" + (firstRow + rowCount) + " / " + tasks.Length
                : tasks.Count(task => !TaskStore.IsDone(task)).ToString();
            format.Alignment = StringAlignment.Far;
            graphics.DrawString(count, rowFont, muted, new RectangleF(100, 0, CardWidth - 114, HeaderHeight), format);
            format.Alignment = StringAlignment.Near;
            if (tasks.Length == 0)
                graphics.DrawString("暂无待办", rowFont, muted, new RectangleF(13, HeaderHeight, CardWidth - 26, RowHeight), format);
            for (int index = 0; index < rowCount && firstRow + index < tasks.Length; index++)
            {
                XElement task = tasks[firstRow + index];
                TaskCard.Draw(graphics, rows[index], task, clipped[index], expanded == (string)task.Attribute("id"));
            }
            if (detail != null)
            {
                graphics.FillRectangle(background, detailBounds);
                var state = graphics.Save();
                graphics.SetClip(new Rectangle(12, detailBounds.Top + 6, CardWidth - 24, detailBounds.Height - 12));
                graphics.DrawString(detail, rowFont, Brushes.White, new RectangleF(14,
                    detailBounds.Top + 6 - detailScroll, CardWidth - 34, detailBounds.Height + maxScroll));
                graphics.Restore(state);
                if (maxScroll > 0)
                {
                    int track = detailBounds.Height - 12;
                    int thumb = Math.Max(8, track * track / (track + maxScroll));
                    graphics.FillRectangle(muted, CardWidth - 8, detailBounds.Top + 6 +
                        detailScroll * (track - thumb) / maxScroll, 2, thumb);
                }
            }
            DrawTabs(graphics, rowFont, format, background, muted);
        }
        return card;
    }

    private void ClickTab(int x)
    {
        if (x < 24 || x >= CardWidth - 24)
        {
            int page = tabStart + (x < 24 ? -TabsPerPage : TabsPerPage);
            if (page < 0 || page >= tabs.Length) return;
            tabStart = page;
        }
        else
        {
            int index = tabStart + (x - 24) / TabWidth;
            if (index >= tabs.Length) return;
            currentTab = tabs[index];
            firstRow = 0;
            RefreshCard();
            return;
        }
        RenderCard();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int x = (int)(e.X / scale), y = (int)(e.Y / scale);
        if (y >= footerTop && y < footerTop + FooterHeight) { ClickTab(x); return; }
        int index = Array.FindIndex(rows, r => r.Contains(x, y));
        if (index < 0 || firstRow + index >= tasks.Length) return;
        XElement task = tasks[firstRow + index];
        string id = (string)task.Attribute("id");
        int rowY = y - rows[index].Top;
        if (x >= 5 && x <= 28 && rowY >= 4 && rowY <= 29)
            TaskPanel.TryWrite(delegate { store.Toggle(id); });
        else if (x >= 29 && rowY < 28)
        {
            if (!clipped[index]) return;
            bool show = expanded != id;
            Collapse();
            if (show) expanded = id;
            RenderCard();
        }
        else if (!store.WidgetLocked) openTask(task);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Delta == 0) return;
        if (maxScroll > 0 && detailBounds.Contains((int)(e.X / scale), (int)(e.Y / scale)))
        {
            detailScroll = Math.Max(0, Math.Min(maxScroll, detailScroll - Math.Sign(e.Delta) * 36));
            RenderCard();
            return;
        }
        int next = Math.Max(0, Math.Min(firstRow - Math.Sign(e.Delta), tasks.Length - VisibleRows));
        if (next == firstRow) return;
        Collapse();
        firstRow = next;
        RenderCard();
    }

    protected override void WndProc(ref Message m)
    {
        if (store != null && store.WidgetLocked && m.Msg == 0x0112 && (m.WParam.ToInt64() & 0xfff0) == 0xf010)
            return;
        base.WndProc(ref m);
        if (store != null && !store.WidgetLocked && m.Msg == 0x0084 && m.Result == new IntPtr(1))
        {
            long coordinates = m.LParam.ToInt64();
            Point client = PointToClient(new Point(unchecked((short)coordinates), unchecked((short)(coordinates >> 16))));
            if (client.Y >= 0 && client.Y < HeaderHeight * scale) m.Result = new IntPtr(2);
        }
        if (m.Msg == 0x02e0 && Visible) BeginInvoke((MethodInvoker)RenderCard);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        if (!store.WidgetLocked) TaskPanel.TryWrite(delegate { store.SetLocation(Location); });
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) return;
        RenderCard();
        MoveBehindApps();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (Visible) MoveBehindApps();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) store.Changed -= RefreshCard;
        base.Dispose(disposing);
    }

    private void MoveBehindApps()
    {
        SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x0013);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction { public byte Operation, Flags, Opacity, AlphaFormat; }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr display, ref Point position,
        ref Size size, IntPtr source, ref Point origin, int key, ref BlendFunction blend, int flags);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}
