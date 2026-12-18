using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

internal static class PopupWheelPainter
{
    internal const int Diameter = 320;
    internal static readonly Color Paper = Color.FromArgb(244, 242, 235);
    internal static void Draw(Graphics g, Size size, WheelAction[] actions, Bitmap[] icons, int selected)
    {
        g.ScaleTransform(size.Width / (float)Diameter, size.Height / (float)Diameter);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        // The form's circular Region clips the exterior without blending with the color key.
        using (var paper = new SolidBrush(Paper)) g.FillRectangle(paper, 0, 0, Diameter, Diameter);
        Color ink = Color.FromArgb(34, 49, 68);
        Color muted = Color.FromArgb(106, 119, 135);
        using (var text = new SolidBrush(ink))
        using (var secondary = new SolidBrush(muted))
        using (var normal = new SolidBrush(Color.FromArgb(255, 254, 250)))
        using (var empty = new SolidBrush(Color.FromArgb(237, 238, 234)))
        using (var active = new LinearGradientBrush(new Rectangle(0, 0, Diameter, Diameter),
            Color.FromArgb(49, 81, 122), Color.FromArgb(32, 57, 91), 90f))
        using (var line = new Pen(Color.FromArgb(222, 224, 222)))
        using (var nameFont = new Font("Microsoft YaHei UI", 12, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var keyFont = new Font("Segoe UI", 10, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var symbolFont = new Font("Segoe UI", 24, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap })
        {
            int[] keys = { 8, 9, 6, 3, 2, 1, 4, 7 };
            string[] directions = { "上", "右上", "右", "右下", "下", "左下", "左", "左上" };
            for (int i = 0; i < 8; i++)
            {
                bool chosen = selected == i;
                using (var sector = new GraphicsPath())
                {
                    float start = -112.5f + i * 45 + 1.2f;
                    sector.AddArc(12, 12, 296, 296, start, 42.6f);
                    sector.AddArc(102, 102, 116, 116, start + 42.6f, -42.6f);
                    sector.CloseFigure();
                    g.FillPath(chosen ? (Brush)active : actions[i] == null ? empty : normal, sector);
                }
                double angle = i * Math.PI / 4;
                float x = 160 + 104 * (float)Math.Sin(angle);
                float y = 160 - 104 * (float)Math.Cos(angle);
                if (icons[i] != null) g.DrawImage(icons[i], x - 13, y - 22, 26, 26);
                else if (actions[i] != null && actions[i].Kind == "web")
                {
                    using (var globe = new Pen(chosen ? Color.White : ink, 1.3f))
                    {
                        g.DrawEllipse(globe, x - 10, y - 19, 20, 20);
                        g.DrawEllipse(globe, x - 4, y - 19, 8, 20);
                        g.DrawLine(globe, x - 10, y - 9, x + 10, y - 9);
                    }
                }
                else g.DrawString(actions[i] == null ? "+" : "◇", symbolFont,
                    chosen ? Brushes.White : secondary, new RectangleF(x - 18, y - 27, 36, 32), format);
                string name = actions[i] == null ? directions[i] : actions[i].Name;
                g.DrawString(name, nameFont, chosen ? Brushes.White : actions[i] == null ? secondary : text,
                    new RectangleF(x - 34, y + 7, 68, 19), format);
                float keyX = 160 + 136 * (float)Math.Sin(angle), keyY = 160 - 136 * (float)Math.Cos(angle);
                g.DrawString(keys[i].ToString(), keyFont, chosen ? Brushes.WhiteSmoke : secondary,
                    new RectangleF(keyX - 10, keyY - 6, 20, 13), format);
            }
            // Cut only the radial separators through to the window transparency key.
            g.SmoothingMode = SmoothingMode.None;
            for (int i = 0; i < 8; i++)
                using (var gap = new GraphicsPath())
                {
                    float start = -112.5f + i * 45 - 1.2f;
                    gap.AddArc(12, 12, 296, 296, start, 2.4f);
                    gap.AddArc(102, 102, 116, 116, start + 2.4f, -2.4f);
                    gap.CloseFigure();
                    g.FillPath(Brushes.Magenta, gap);
                }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(selected == 8 ? (Brush)active : normal, 109, 109, 102, 102);
            g.DrawEllipse(line, 109, 109, 102, 102);
            g.DrawImage(AppIcon.Brand, 145, 122, 30, 30);
            string center = selected >= 0 && selected < 8
                ? (actions[selected] == null ? "尚未绑定" : actions[selected].Name) : "工作站";
            g.DrawString(center, nameFont, selected == 8 ? Brushes.White : text,
                new RectangleF(115, 158, 90, 20), format);
            g.DrawString(selected < 0 || selected == 8 ? "5 / Enter" : "松开执行", keyFont,
                selected == 8 ? Brushes.WhiteSmoke : secondary, new RectangleF(115, 180, 90, 15), format);
        }
    }
}
