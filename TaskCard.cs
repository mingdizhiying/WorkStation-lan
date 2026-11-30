using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Xml.Linq;

internal static class TaskCard
{
    internal static void Draw(Graphics graphics, Rectangle rect, XElement task, bool dark, bool selected)
    {
        if (rect.Width < 45 || rect.Height < 38) return;
        string priority = TaskStore.Priority(task);
        Color accent = priority == "高" ? Color.FromArgb(230, 97, 105) : priority == "低"
            ? Color.FromArgb(70, 170, 119) : Color.FromArgb(79, 150, 227);
        bool done = TaskStore.IsDone(task);
        Color paper = dark ? Color.FromArgb(199, 32, 40, 53) : selected ? Color.FromArgb(230, 239, 252) : Color.White;
        Color ink = dark ? Color.White : TaskPanel.Ink;
        Color muted = dark ? Color.FromArgb(211, 222, 234) : Color.FromArgb(90, 108, 127);
        using (var fill = new SolidBrush(paper))
        using (var titleBrush = new SolidBrush(done ? muted : ink))
        using (var notesBrush = new SolidBrush(muted))
        using (var bar = new SolidBrush(accent))
        using (var pen = new Pen(accent, 1.4f))
        using (var title = new Font("Microsoft YaHei UI", 13, GraphicsUnit.Pixel))
        using (var notesFont = new Font("Microsoft YaHei UI", 11, GraphicsUnit.Pixel))
        using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
        using (var shape = new GraphicsPath())
        {
            const int d = 10;
            shape.AddArc(rect.X, rect.Y, d, d, 180, 90);
            shape.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            shape.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            shape.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            shape.CloseFigure();
            graphics.FillPath(fill, shape);
            graphics.FillRectangle(bar, rect.X + 4, rect.Bottom - 3, rect.Width - 8, 2);
            int x = rect.X + 9, y = rect.Y + 10;
            graphics.DrawRectangle(pen, x, y, 12, 12);
            if (done)
                graphics.DrawLines(pen, new[] { new Point(x + 2, y + 6), new Point(x + 5, y + 9), new Point(x + 10, y + 3) });
            string caption = task.Value;
            DateTime due;
            if (DateTime.TryParseExact((string)task.Attribute("due"), "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out due))
                caption += " —— " + due.ToString(due.TimeOfDay == TimeSpan.Zero ? "M.d" : "M.d HH:mm", CultureInfo.InvariantCulture);
            graphics.DrawString(caption, title, titleBrush, new RectangleF(rect.X + 30, rect.Y + 4, rect.Width - 37, 23), format);
            string notes = (string)task.Attribute("notes");
            if (!string.IsNullOrWhiteSpace(notes))
                graphics.DrawString(notes.Replace('\r', ' ').Replace('\n', ' '), notesFont, notesBrush,
                    new RectangleF(rect.X + 30, rect.Y + 27, rect.Width - 37, 19), format);
        }
    }
}
