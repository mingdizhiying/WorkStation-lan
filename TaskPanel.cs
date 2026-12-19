using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

internal sealed class TaskPanel : Panel
{
    internal static readonly Color Paper = Color.FromArgb(245, 248, 252);
    internal static readonly Color Ink = Color.FromArgb(25, 40, 59);
    private readonly TaskStore store;
    private readonly Action<XElement> openTask;
    internal string CurrentTab { get; private set; }
    private readonly FlowLayoutPanel tabs = new FlowLayoutPanel { Dock = DockStyle.Fill,
        WrapContents = false, AutoScroll = true };
    private readonly Button rename = new Button { Text = "改名", Width = 60, Dock = DockStyle.Right };
    private readonly string[] modes = { "time", "priority", "tab" };
    private readonly ComboBox sort = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
        Dock = DockStyle.Right, Width = 125, AccessibleName = "待办排序方式" };
    private readonly FlowLayoutPanel cards = new FlowLayoutPanel { Dock = DockStyle.Fill,
        AutoScroll = true, WrapContents = true, Padding = new Padding(0, 8, 0, 8) };
    private readonly TextBox input = new TextBox { Dock = DockStyle.Fill, MaxLength = 240, AccessibleName = "新待办名称" };
    private readonly Label progress = new Label { Dock = DockStyle.Top, Height = 30,
        ForeColor = Color.FromArgb(100, 117, 139) };

    internal TaskPanel(TaskStore store, Action<XElement> openTask)
    {
        this.store = store;
        this.openTask = openTask;
        Dock = DockStyle.Fill;
        Padding = new Padding(24, 14, 16, 12);
        BackColor = Paper;
        var composer = new Panel { Dock = DockStyle.Top, Height = 38 };
        var add = new Button { Text = "添加", Dock = DockStyle.Right, Width = 72, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(38, 78, 128), ForeColor = Color.White };
        add.FlatAppearance.BorderSize = 0;
        composer.Controls.Add(input);
        composer.Controls.Add(add);
        var sortRow = new Panel { Dock = DockStyle.Top, Height = 36 };
        sort.Items.AddRange(new object[] { "按截止时间", "按优先级", "按标签页" });
        sort.SelectedIndex = Math.Max(0, Array.IndexOf(modes, store.TaskSort));
        sort.SelectedIndexChanged += delegate
        {
            string mode = modes[sort.SelectedIndex];
            if (store.TaskSort == mode) return;
            TryWrite(delegate { store.SetTaskSort(mode); });
            sort.SelectedIndex = Math.Max(0, Array.IndexOf(modes, store.TaskSort));
        };
        sortRow.Controls.Add(new Label { Text = "已完成置后 · 排序自动保存", Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(100, 117, 139), TextAlign = ContentAlignment.MiddleLeft });
        sortRow.Controls.Add(sort);
        add.Click += delegate { AddTask(); };
        input.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTask(); }
        };
        Controls.Add(cards);
        Controls.Add(composer);
        Controls.Add(sortRow);
        var strip = new Panel { Dock = DockStyle.Top, Height = 54 };
        var actions = new Panel { Dock = DockStyle.Right, Width = 152 };
        var create = new Button { Text = "＋ 标签页", Dock = DockStyle.Fill };
        create.Click += delegate { EditTab(null); };
        rename.Click += delegate { EditTab(CurrentTab); };
        actions.Controls.Add(create);
        actions.Controls.Add(rename);
        strip.Controls.Add(tabs);
        var holder = new Panel { Dock = DockStyle.Right, Width = actions.Width, Padding = new Padding(0, 0, 0, 20) };
        holder.Controls.Add(actions);
        strip.Controls.Add(holder);
        Controls.Add(strip);
        Controls.Add(progress);
        Controls.Add(new Label { Text = "我的待办", Dock = DockStyle.Top, Height = 44,
            Font = new Font("Microsoft YaHei UI", 20, FontStyle.Bold), ForeColor = Ink });
        cards.ClientSizeChanged += delegate { LayoutCards(); };
        store.Changed += RefreshTasks;
        RefreshTasks();
    }

    private void EditTab(string id)
    {
        using (var dialog = new Form { Text = id == null ? "新建标签页" : "重命名标签页",
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(320, 100), Font = Font })
        {
            var name = new TextBox { Text = id == null ? "" : store.TabName(id), MaxLength = 24,
                Location = new Point(16, 14), Width = 288 };
            var save = new Button { Text = "保存", Bounds = new Rectangle(224, 54, 80, 32) };
            save.Click += delegate
            {
                try
                {
                    TryWrite(delegate
                    {
                        SelectTab(store.SaveTab(id, name.Text));
                        dialog.Close();
                    });
                }
                catch (ArgumentException ex) { MessageBox.Show(dialog, ex.Message); }
            };
            dialog.Controls.AddRange(new Control[] { name, save });
            dialog.AcceptButton = save;
            dialog.ShowDialog(FindForm());
        }
    }

    private void SelectTab(string id)
    {
        CurrentTab = id;
        cards.AutoScrollPosition = Point.Empty;
        RefreshTasks();
        foreach (Control button in tabs.Controls)
            if ((string)button.Tag == id) tabs.ScrollControlIntoView(button);
    }

    private void RefreshTabs()
    {
        var ids = new string[] { null }.Concat(store.Tabs).ToArray();
        while (tabs.Controls.Count < ids.Length)
        {
            var button = new Button { AutoSize = true, Height = 32, FlatStyle = FlatStyle.Flat,
                UseMnemonic = false, Margin = new Padding(0, 0, 6, 0) };
            button.FlatAppearance.BorderSize = 0;
            button.Click += delegate { SelectTab((string)button.Tag); };
            tabs.Controls.Add(button);
        }
        for (int i = 0; i < ids.Length; i++)
        {
            Control button = tabs.Controls[i];
            button.Tag = ids[i];
            button.Text = store.TabName(ids[i]);
            button.BackColor = CurrentTab == ids[i] ? Color.FromArgb(38, 78, 128) : Color.White;
            button.ForeColor = CurrentTab == ids[i] ? Color.White : Ink;
        }
        rename.Enabled = CurrentTab != null;
    }

    private void AddTask()
    {
        string title = input.Text.Trim();
        if (title.Length == 0) { input.Focus(); return; }
        TryWrite(delegate { store.Add(title, tab: CurrentTab ?? TaskStore.DefaultTab); input.Clear(); });
    }

    private void RefreshTasks()
    {
        int scroll = -cards.AutoScrollPosition.Y;
        cards.SuspendLayout();
        Control[] old = cards.Controls.Cast<Control>().ToArray();
        cards.Controls.Clear();
        foreach (Control control in old) control.Dispose();
        RefreshTabs();
        XElement[] tasks = store.InTab(CurrentTab);
        sort.SelectedIndex = Math.Max(0, Array.IndexOf(modes, store.TaskSort));
        progress.Text = tasks.Length == 0 ? "添加第一条待办" :
            string.Format("{0} / {1} 项已完成", tasks.Count(TaskStore.IsDone), tasks.Length);
        foreach (XElement task in tasks)
            cards.Controls.Add(new PriorityTaskCard(task, store.TabName(TaskStore.TabOf(task)),
                delegate { TryWrite(delegate { store.Toggle((string)task.Attribute("id")); }); },
                delegate { openTask(task); },
                delegate
                {
                    if (MessageBox.Show(FindForm(), "删除「" + task.Value + "」？", "删除待办",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                        TryWrite(delegate { store.Delete((string)task.Attribute("id")); });
                }));
        LayoutCards();
        cards.ResumeLayout();
        cards.AutoScrollPosition = new Point(0, scroll);
    }

    private void LayoutCards()
    {
        int available = Math.Max(1, cards.ClientSize.Width - cards.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        int columns = available >= 470 ? 2 : 1;
        int width = Math.Max(1, available / columns - 12);
        foreach (Control card in cards.Controls)
            if (card.Width != width) card.Width = width;
    }

    internal static void TryWrite(Action change)
    {
        try { change(); }
        catch (IOException ex) { Workstation.ShowError(ex); }
        catch (UnauthorizedAccessException ex) { Workstation.ShowError(ex); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) store.Changed -= RefreshTasks;
        base.Dispose(disposing);
    }
}

internal sealed class PriorityTaskCard : UserControl
{
    private readonly Color accent;

    internal PriorityTaskCard(XElement task, string tabName, Action toggle, Action edit, Action delete)
    {
        DoubleBuffered = true;
        BackColor = Color.White;
        Margin = new Padding(0, 0, 12, 14);
        Size = new Size(260, 174);
        AccessibleName = task.Value;
        string priority = TaskStore.Priority(task);
        bool done = TaskStore.IsDone(task);
        accent = priority == "高" ? Color.FromArgb(190, 70, 83) :
            priority == "低" ? Color.FromArgb(56, 132, 94) : Color.FromArgb(54, 109, 195);
        var check = new CheckBox { Checked = done, Location = new Point(16, 18), Size = new Size(20, 24),
            AccessibleName = "完成 " + task.Value };
        check.CheckedChanged += delegate { toggle(); };
        var title = new Label { Text = task.Value, AutoEllipsis = true, Location = new Point(45, 16),
            Size = new Size(190, 42), Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            ForeColor = done ? Color.FromArgb(118, 129, 146) : TaskPanel.Ink, Cursor = Cursors.Hand,
            Font = new Font("Microsoft YaHei UI", 10, done ? FontStyle.Strikeout : FontStyle.Bold) };
        title.Click += delegate { edit(); };
        DateTime deadline;
        string due = DateTime.TryParseExact((string)task.Attribute("due"), "s", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out deadline) ? "截止 " + deadline.ToString("MM.dd HH:mm") : "无截止时间";
        var date = new Label { Text = due + " · " + tabName, AutoEllipsis = true, UseMnemonic = false, Location = new Point(45, 63), Size = new Size(190, 20),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            ForeColor = Color.FromArgb(98, 115, 136), Font = new Font("Microsoft YaHei UI", 9) };
        var notes = new Label { Text = (string)task.Attribute("notes") ?? "", AutoEllipsis = true,
            Location = new Point(45, 88), Size = new Size(190, 38),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
            ForeColor = Color.FromArgb(98, 115, 136), Font = new Font("Microsoft YaHei UI", 9) };
        var badge = new Label { Text = "● " + (priority == "一般" ? "一般" : priority + "优先级"),
            Location = new Point(16, 140), Size = new Size(95, 22), ForeColor = accent,
            Font = new Font("Microsoft YaHei UI", 8.5f) };
        var editButton = new Button { Text = "编辑", FlatStyle = FlatStyle.Flat, Size = new Size(48, 25),
            Location = new Point(135, 136), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        var deleteButton = new Button { Text = "删除", FlatStyle = FlatStyle.Flat, Size = new Size(48, 25),
            Location = new Point(190, 136), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        editButton.FlatAppearance.BorderSize = deleteButton.FlatAppearance.BorderSize = 0;
        editButton.ForeColor = deleteButton.ForeColor = Color.FromArgb(98, 115, 136);
        editButton.Click += delegate { edit(); };
        deleteButton.Click += delegate { delete(); };
        Controls.AddRange(new Control[] { check, title, date, notes, badge, editButton, deleteButton });
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var line = new Pen(Color.FromArgb(226, 233, 242)))
        using (GraphicsPath shape = CardOutline())
            e.Graphics.DrawPath(line, shape);
        using (var bar = new SolidBrush(accent))
            e.Graphics.FillRectangle(bar, 1, 1, Math.Max(0, Width - 2), 3);
    }

    private GraphicsPath CardOutline()
    {
        var path = new GraphicsPath();
        float d = Math.Min(20, Math.Max(1, Math.Min(Width - 1, Height - 1)));
        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(Width - d - 1, 0, d, d, 270, 90);
        path.AddArc(Width - d - 1, Height - d - 1, d, d, 0, 90);
        path.AddArc(0, Height - d - 1, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width <= 1 || Height <= 1) return;
        Region previous = Region;
        using (GraphicsPath path = CardOutline()) Region = new Region(path);
        if (previous != null) previous.Dispose();
        Invalidate();
    }
}
