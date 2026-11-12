using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Linq;

internal sealed class TaskStore
{
    private readonly string path;
    private XElement data;
    internal event Action Changed;

    internal TaskStore(string path)
    {
        this.path = path;
        data = File.Exists(path) ? XElement.Load(path) : new XElement("workstation");
        if (data.Name != "workstation") throw new InvalidDataException("待办文件格式不正确。");
    }

    internal bool WidgetVisible { get { return (bool?)data.Attribute("widget") ?? false; } }
    internal bool WidgetLocked { get { return (bool?)data.Attribute("locked") ?? false; } }
    internal Point? WidgetLocation
    {
        get
        {
            int? x = (int?)data.Attribute("x"), y = (int?)data.Attribute("y");
            return x.HasValue && y.HasValue ? new Point(x.Value, y.Value) : (Point?)null;
        }
    }
    internal XElement[] Tasks { get { return data.Elements("task").Select(task => new XElement(task)).ToArray(); } }

    internal void SetWidget(bool visible) { Save(next => next.SetAttributeValue("widget", visible)); }
    internal void SetLocked(bool locked) { Save(next => next.SetAttributeValue("locked", locked)); }
    internal void SetLocation(Point location)
    {
        if (WidgetLocation == location) return;
        Save(next =>
        {
            next.SetAttributeValue("x", location.X);
            next.SetAttributeValue("y", location.Y);
        });
    }
    internal void Add(string title, string priority = "一般", DateTime? due = null, string notes = null)
    {
        Save(next =>
        {
            var task = new XElement("task", new XAttribute("id", Guid.NewGuid()));
            SetDetails(task, title, priority, due, notes);
            next.Add(task);
        });
    }

    internal void Edit(string id, string title, string priority, DateTime? due, string notes)
    {
        Save(next => SetDetails(Find(next, id), title, priority, due, notes));
    }

    private static void SetDetails(XElement task, string title, string priority, DateTime? due, string notes)
    {
        task.Value = title;
        task.SetAttributeValue("priority", priority);
        task.SetAttributeValue("due", due.HasValue ? due.Value.ToString("s", System.Globalization.CultureInfo.InvariantCulture) : null);
        task.SetAttributeValue("notes", string.IsNullOrEmpty(notes) ? null : notes);
    }

    internal static string Priority(XElement task) { return (string)task.Attribute("priority") ?? "一般"; }

    internal void Toggle(string id)
    {
        Save(next =>
        {
            XElement task = Find(next, id);
            task.SetAttributeValue("done", !IsDone(task));
        });
    }

    internal void Delete(string id) { Save(next => Find(next, id).Remove()); }
    internal static bool IsDone(XElement task) { return (bool?)task.Attribute("done") ?? false; }
    private static XElement Find(XElement root, string id)
    {
        return root.Elements("task").Single(task => (string)task.Attribute("id") == id);
    }

    private void Save(Action<XElement> change)
    {
        var next = new XElement(data);
        change(next);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + ".tmp";
        next.Save(temporary);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
        data = next;
        if (Changed != null) Changed();
    }
}

internal sealed class Workstation : IDisposable
{
    private readonly TaskStore store;
    private HomePage home;
    private DesktopTasks widget;
    private bool disposing;

    internal Workstation()
    {
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Workstation");
        store = new TaskStore(Path.Combine(directory, "tasks.xml"));
        ApplyWidgetSetting();
        store.Changed += ApplyWidgetSetting;
    }

    internal void OpenHome()
    {
        if (home == null || home.IsDisposed) home = new HomePage(store, SetWidget);
        if (!home.Visible) home.Show();
        if (home.WindowState == FormWindowState.Minimized) home.WindowState = FormWindowState.Normal;
        home.Activate();
    }

    internal void ToggleWidget() { SetWidget(!store.WidgetVisible); }

    private void OpenTask(XElement task)
    {
        OpenHome();
        home.OpenTask(task);
    }

    private void SetWidget(bool visible)
    {
        try { store.SetWidget(visible); }
        catch (IOException ex) { ShowError(ex); }
        catch (UnauthorizedAccessException ex) { ShowError(ex); }
    }

    private void ApplyWidgetSetting()
    {
        if (!store.WidgetVisible)
        {
            if (widget != null) widget.Hide();
            return;
        }
        if (widget == null)
        {
            widget = new DesktopTasks(store, OpenTask);
            widget.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!disposing && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    SetWidget(false);
                }
            };
        }
        if (!widget.Visible) widget.Show();
    }

    internal static void ShowError(Exception ex)
    {
        MessageBox.Show(ex.Message, "无法保存工作站数据", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    public void Dispose()
    {
        disposing = true;
        store.Changed -= ApplyWidgetSetting;
        if (home != null) home.Dispose();
        if (widget != null) widget.Dispose();
    }
}

internal sealed class HomePage : Form
{
    private readonly TaskStore store;
    private readonly Panel content = new Panel { Dock = DockStyle.Fill };
    private readonly TaskPanel tasks;
    private readonly Panel settings = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24), Visible = false };
    private readonly CheckBox visibility;
    private readonly Button homeButton;
    private readonly Button settingsButton;
    private readonly Button widgetButton;
    private readonly Button lockButton;
    private readonly FlowLayoutPanel tools;
    private Panel detail;
    private string detailId;
    private bool refreshing;

    internal HomePage(TaskStore store, Action<bool> setWidget)
    {
        this.store = store;
        Text = "工作站";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(840, 530);
        MinimumSize = new Size(580, 360);
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = TaskPanel.Paper;
        AutoScaleMode = AutoScaleMode.Dpi;
        var sidebar = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 150, Padding = new Padding(12),
            BackColor = Color.FromArgb(25, 40, 59), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        sidebar.Controls.Add(new Label { Text = "工作站", Width = 118, Height = 54, ForeColor = Color.White,
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) });
        homeButton = NavButton("主页", delegate { Navigate(false); });
        settingsButton = NavButton("设置", delegate { Navigate(true); });
        sidebar.Controls.Add(homeButton);
        sidebar.Controls.Add(settingsButton);
        tasks = new TaskPanel(store, false, OpenTask);
        tools = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(20, 10, 0, 0) };
        widgetButton = new Button { AutoSize = true, Height = 30 };
        lockButton = new Button { AutoSize = true, Height = 30 };
        widgetButton.Click += delegate { setWidget(!store.WidgetVisible); };
        lockButton.Click += delegate { TaskPanel.TryWrite(delegate { store.SetLocked(!store.WidgetLocked); }); };
        var newTask = new Button { Text = "新建待办", AutoSize = true, Height = 30 };
        newTask.Click += delegate { OpenTask(null); };
        tools.Controls.AddRange(new Control[] { widgetButton, lockButton, newTask });
        visibility = new CheckBox { Text = "在桌面显示待办组件", Dock = DockStyle.Top, Height = 42 };
        visibility.CheckedChanged += delegate
        {
            if (!refreshing)
            {
                setWidget(visibility.Checked);
                RefreshSettings();
            }
        };
        settings.Controls.Add(visibility);
        settings.Controls.Add(new Label { Text = "设置", Dock = DockStyle.Top, Height = 45,
            Font = new Font(Font.FontFamily, 17, FontStyle.Bold), ForeColor = TaskPanel.Ink });
        content.Controls.Add(settings);
        content.Controls.Add(tasks);
        content.Controls.Add(tools);
        Controls.Add(content);
        Controls.Add(sidebar);
        store.Changed += RefreshSettings;
        RefreshSettings();
        Navigate(false);
    }

    private static Button NavButton(string text, EventHandler click)
    {
        var button = new Button { Text = text, Width = 118, Height = 40, FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
        button.FlatAppearance.BorderSize = 0;
        button.Click += click;
        return button;
    }

    private void Navigate(bool showSettings)
    {
        CloseDetail();
        tasks.Visible = !showSettings;
        tools.Visible = !showSettings;
        settings.Visible = showSettings;
        Color selected = Color.FromArgb(50, 73, 103);
        homeButton.BackColor = showSettings ? Color.Transparent : selected;
        settingsButton.BackColor = showSettings ? selected : Color.Transparent;
    }

    private void RefreshSettings()
    {
        refreshing = true;
        visibility.Checked = store.WidgetVisible;
        widgetButton.Text = store.WidgetVisible ? "隐藏桌面待办" : "显示桌面待办";
        lockButton.Text = store.WidgetLocked ? "解锁桌面位置" : "锁定桌面位置";
        lockButton.Enabled = store.WidgetVisible;
        refreshing = false;
        if (detailId != null && !store.Tasks.Any(task => (string)task.Attribute("id") == detailId))
            Navigate(false);
    }

    internal void OpenTask(XElement task)
    {
        Navigate(false);
        string id = task == null ? null : (string)task.Attribute("id");
        detailId = id;
        detail = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24), AutoScroll = true };
        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var title = new TextBox { Text = task == null ? "" : task.Value, MaxLength = 240 };
        var priority = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        priority.Items.AddRange(new object[] { "低", "一般", "高" });
        priority.SelectedItem = task == null ? "一般" : TaskStore.Priority(task);
        if (priority.SelectedIndex < 0) priority.SelectedIndex = 1;
        var due = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd HH:mm",
            ShowCheckBox = true };
        DateTime date;
        if (task != null && DateTime.TryParse((string)task.Attribute("due"), out date) && date >= due.MinDate && date <= due.MaxDate)
            due.Value = date;
        else due.Checked = false;
        var notes = new TextBox { Text = task == null ? "" : (string)task.Attribute("notes") ?? "", Multiline = true,
            Height = 95, ScrollBars = ScrollBars.Vertical, MaxLength = 4000 };
        AddRow(form, "事件名称", title);
        AddRow(form, "优先级", priority);
        AddRow(form, "截止时间（可选）", due);
        AddRow(form, "备注（可选）", notes);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42 };
        var saveDetails = new Button { Text = "保存" };
        var back = new Button { Text = "返回" };
        buttons.Controls.AddRange(new Control[] { saveDetails, back });
        saveDetails.Click += delegate
        {
            if (string.IsNullOrWhiteSpace(title.Text)) { title.Focus(); return; }
            TaskPanel.TryWrite(delegate
            {
                DateTime? deadline = due.Checked ? due.Value : (DateTime?)null;
                if (id == null) store.Add(title.Text.Trim(), (string)priority.SelectedItem, deadline, notes.Text);
                else store.Edit(id, title.Text.Trim(), (string)priority.SelectedItem, deadline, notes.Text);
                Navigate(false);
            });
        };
        back.Click += delegate { Navigate(false); };
        detail.Controls.Add(buttons);
        detail.Controls.Add(form);
        detail.Controls.Add(new Label { Text = task == null ? "新建待办" : "编辑待办", Dock = DockStyle.Top, Height = 44,
            Font = new Font(Font.FontFamily, 17, FontStyle.Bold) });
        tasks.Hide();
        content.Controls.Add(detail);
        detail.BringToFront();
        title.Focus();
    }

    private static void AddRow(TableLayoutPanel form, string label, Control field)
    {
        int row = form.RowCount++;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        field.Dock = DockStyle.Top;
        field.AccessibleName = label;
        form.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 0, 9) }, 0, row);
        form.Controls.Add(field, 1, row);
    }

    private void CloseDetail()
    {
        detailId = null;
        if (detail == null) return;
        detail.Dispose();
        detail = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) store.Changed -= RefreshSettings;
        base.Dispose(disposing);
    }
}

internal sealed class DesktopTasks : Form
{
    private readonly TaskStore store;

    internal DesktopTasks(TaskStore store, Action<XElement> openTask)
    {
        this.store = store;
        Font = new Font("Microsoft YaHei UI", 9);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(360, 340);
        MinimumSize = new Size(310, 230);
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Point? saved = store.WidgetLocation;
        Location = saved.HasValue && Screen.AllScreens.Any(screen =>
            screen.WorkingArea.IntersectsWith(new Rectangle(saved.Value, new Size(80, 24))))
            ? saved.Value : new Point(Math.Max(area.Left, area.Right - Width - 20), area.Top + 20);
        Controls.Add(new TaskPanel(store, true, openTask));
        store.Changed += RefreshLock;
        RefreshLock();
    }

    private void RefreshLock() { Text = store.WidgetLocked ? "桌面待办（已锁定）" : "桌面待办（可拖动）"; }

    protected override void WndProc(ref Message m)
    {
        if (store != null && store.WidgetLocked && m.Msg == 0x0112)
        {
            long command = m.WParam.ToInt64() & 0xfff0;
            if (command == 0xf010 || command == 0xf000 || command == 0xf030) return;
        }
        base.WndProc(ref m);
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        if (!store.WidgetLocked) TaskPanel.TryWrite(delegate { store.SetLocation(Location); });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) store.Changed -= RefreshLock;
        base.Dispose(disposing);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) MoveBehindApps();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (Visible) MoveBehindApps();
    }

    private void MoveBehindApps()
    {
        SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x0013);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}

internal sealed class TaskPanel : Panel
{
    internal static readonly Color Paper = Color.FromArgb(245, 248, 252);
    internal static readonly Color Ink = Color.FromArgb(25, 40, 59);
    private readonly TaskStore store;
    private readonly TextBox input = new TextBox { Dock = DockStyle.Fill, MaxLength = 240 };
    private readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };
    private readonly Label progress = new Label { Dock = DockStyle.Top, Height = 29, ForeColor = Color.FromArgb(73, 91, 113) };
    private readonly Button toggle;
    private readonly Button edit;
    private readonly Button delete;
    private readonly Button save;
    internal TaskPanel(TaskStore store, bool compact, Action<XElement> openTask)
    {
        this.store = store;
        Dock = DockStyle.Fill;
        BackColor = Paper;
        Padding = new Padding(compact ? 12 : 24);
        var header = new Label { Text = compact ? "待办" : "待办事项", Dock = DockStyle.Top, Height = 38,
            Font = new Font("Microsoft YaHei UI", compact ? 14 : 19, FontStyle.Bold), ForeColor = Ink };
        var composer = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 4, 0, 5) };
        save = ActionButton("添加", delegate { SaveInput(); });
        save.Dock = DockStyle.Right;
        save.BackColor = Color.FromArgb(38, 78, 128);
        save.ForeColor = Color.White;
        composer.Controls.Add(input);
        composer.Controls.Add(save);
        input.AccessibleName = "待办内容";
        input.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveInput(); }
        };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, WrapContents = false };
        toggle = ActionButton("完成", delegate { WithSelection(task => store.Toggle(Id(task))); });
        edit = ActionButton("编辑", delegate { WithSelection(openTask); });
        delete = ActionButton("删除", delegate { DeleteSelected(); });
        actions.Controls.AddRange(new Control[] { toggle, edit, delete });
        list.ItemHeight = compact ? 30 : 40;
        list.AccessibleName = "待办列表";
        list.DrawItem += DrawTask;
        list.SelectedIndexChanged += delegate { RefreshActions(); };
        if (compact)
            list.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                int index = list.IndexFromPoint(e.Location);
                if (!store.WidgetLocked && e.Button == MouseButtons.Left && index >= 0)
                    openTask((XElement)list.Items[index]);
            };
        else list.DoubleClick += delegate { WithSelection(openTask); };
        list.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (!compact && e.KeyCode == Keys.Space)
            {
                e.SuppressKeyPress = true;
                WithSelection(task => store.Toggle(Id(task)));
            }
        };
        Controls.Add(list);
        Controls.Add(actions);
        Controls.Add(composer);
        Controls.Add(progress);
        Controls.Add(header);
        composer.Visible = actions.Visible = !compact;
        store.Changed += RefreshTasks;
        RefreshTasks();
    }

    private static Button ActionButton(string text, EventHandler click)
    {
        var button = new Button { Text = text, Width = 72, Height = 30, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(226, 235, 247), ForeColor = Ink };
        button.FlatAppearance.BorderSize = 0;
        button.Click += click;
        return button;
    }

    private XElement Selected { get { return list.SelectedItem as XElement; } }
    private static string Id(XElement task) { return (string)task.Attribute("id"); }

    private void RefreshTasks()
    {
        string selected = Selected == null ? null : Id(Selected);
        XElement[] tasks = store.Tasks;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (XElement task in tasks.OrderBy(TaskStore.IsDone))
        {
            int index = list.Items.Add(task);
            if (Id(task) == selected) list.SelectedIndex = index;
        }
        list.EndUpdate();
        progress.Text = tasks.Length == 0 ? "添加第一条待办" :
            string.Format("{0} 项待办 · {1} 项已完成", tasks.Count(task => !TaskStore.IsDone(task)), tasks.Count(TaskStore.IsDone));
        RefreshActions();
    }

    private void RefreshActions()
    {
        XElement task = Selected;
        toggle.Enabled = edit.Enabled = delete.Enabled = task != null;
        toggle.Text = task != null && TaskStore.IsDone(task) ? "重新打开" : "完成";
    }

    private void DrawTask(object sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0) return;
        XElement task = (XElement)list.Items[e.Index];
        bool done = TaskStore.IsDone(task);
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var textBounds = Rectangle.Inflate(e.Bounds, -8, 0);
        string due = (string)task.Attribute("due");
        string caption = (done ? "✓  " : "○  ") + task.Value + "  ·  " + TaskStore.Priority(task);
        if (due != null) caption += "  ·  " + due.Replace('T', ' ').Substring(0, Math.Min(16, due.Length));
        TextRenderer.DrawText(e.Graphics, caption, e.Font, textBounds,
            selected ? SystemColors.HighlightText : done ? Color.DimGray : Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    private void SaveInput()
    {
        string title = input.Text.Trim();
        if (title.Length == 0) { input.Focus(); return; }
        TryWrite(delegate
        {
            store.Add(title);
            input.Clear();
        });
    }

    private void DeleteSelected()
    {
        XElement task = Selected;
        if (task == null) return;
        if (MessageBox.Show(FindForm(), "删除这条待办？", "删除待办",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
            TryWrite(delegate { store.Delete(Id(task)); });
    }

    private void WithSelection(Action<XElement> change)
    {
        XElement task = Selected;
        if (task != null) TryWrite(delegate { change(task); });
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
