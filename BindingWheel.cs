using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class BindingWheel : Control
{
    private readonly TaskStore store;
    private readonly string[] directions;
    private readonly int[] numbers;
    private readonly Action<int> open;
    private readonly WheelAction[] actions = new WheelAction[8];
    private readonly Bitmap[] icons = new Bitmap[8];
    private int hover = -1, keyboardSlot;

    internal BindingWheel(TaskStore store, string[] directions, int[] numbers, Action<int> open)
    {
        this.store = store;
        this.directions = directions;
        this.numbers = numbers;
        this.open = open;
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        AccessibleName = "轮盘绑定。方向键切换槽位，Enter 编辑。";
    }

    internal void Reload()
    {
        for (int i = 0; i < actions.Length; i++)
        {
            if (icons[i] != null) icons[i].Dispose();
            icons[i] = null;
            actions[i] = store.GetAction(i);
            WheelAction action = actions[i];
            if (action == null || (action.Kind != "app" && action.Kind != "plugin") || !action.IsValid()) continue;
            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(action.Target))
                    if (icon != null) icons[i] = icon.ToBitmap();
            }
            catch (ArgumentException) { }
            catch (System.IO.IOException) { }
            catch (System.ComponentModel.Win32Exception) { }
            catch (UnauthorizedAccessException) { }
        }
        Invalidate();
    }

    private float Radius { get { return Math.Max(0, (Math.Min(Width, Height) - 12) / 2f); } }

    private int Hit(Point point)
    {
        float x = point.X - Width / 2f, y = point.Y - Height / 2f;
        float distance = (float)Math.Sqrt(x * x + y * y);
        if (Radius <= 0 || distance < Radius * .31f || distance > Radius) return -1;
        return ((int)Math.Floor((Math.Atan2(x, -y) * 180 / Math.PI + 382.5) / 45)) % 8;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Radius <= 0) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(Width / 2f, Height / 2f);
        float scale = Radius / 200f;
        g.ScaleTransform(scale, scale);
        using (var empty = new SolidBrush(Color.FromArgb(232, 240, 250)))
        using (var bound = new SolidBrush(Color.FromArgb(205, 224, 249)))
        using (var active = new SolidBrush(Color.FromArgb(175, 207, 249)))
        using (var center = new SolidBrush(Color.FromArgb(27, 45, 68)))
        using (var ink = new SolidBrush(TaskPanel.Ink))
        using (var divider = new Pen(BackColor, 2.5f))
        using (var title = new Font("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var caption = new Font("Microsoft YaHei UI", 13, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            for (int i = 0; i < actions.Length; i++)
            {
                float start = -112.5f + i * 45;
                g.FillPie(i == hover || (Focused && i == keyboardSlot) ? active : actions[i] == null ? empty : bound,
                    -200, -200, 400, 400, start, 45);
                g.DrawPie(divider, -200, -200, 400, 400, start, 45);
            }
            g.FillEllipse(center, -62, -62, 124, 124);
            g.DrawString("首页", title, Brushes.White, new RectangleF(-54, -23, 108, 24), format);
            g.DrawString("5 / Enter", caption, Brushes.WhiteSmoke, new RectangleF(-54, 2, 108, 23), format);
            for (int i = 0; i < actions.Length; i++)
            {
                double angle = i * Math.PI / 4;
                float x = 133 * (float)Math.Sin(angle), y = -133 * (float)Math.Cos(angle);
                Bitmap icon = icons[i];
                if (icon != null) g.DrawImage(icon, x - 15, y - 30, 30, 30);
                g.DrawString(directions[i] + " · " + numbers[i], caption, ink,
                    new RectangleF(x - 46, y + (icon == null ? -20 : 0), 92, 19), format);
                g.DrawString(actions[i] == null ? "＋ 绑定" : actions[i].Name, title, ink,
                    new RectangleF(x - 43, y + (icon == null ? 0 : 19), 86, 22), format);
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int slot = Hit(e.Location);
        if (hover == slot) return;
        hover = slot;
        Cursor = hover < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hover = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int slot = Hit(e.Location);
        if (e.Button != MouseButtons.Left || slot < 0) return;
        keyboardSlot = slot;
        open(slot);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        switch (key)
        {
            case Keys.Left: case Keys.Up: keyboardSlot = (keyboardSlot + 7) % 8; break;
            case Keys.Right: case Keys.Down: keyboardSlot = (keyboardSlot + 1) % 8; break;
            case Keys.Enter: open(keyboardSlot); return true;
            default: return base.ProcessCmdKey(ref msg, key);
        }
        Invalidate();
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            foreach (Bitmap icon in icons)
                if (icon != null) icon.Dispose();
        base.Dispose(disposing);
    }
}
