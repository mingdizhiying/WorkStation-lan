using System;
using System.Drawing;
using System.IO;
using System.Linq;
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
    internal int WidgetZoom { get { return Math.Max(75, Math.Min(200, (int?)data.Attribute("widgetZoom") ?? 125)); } }
    internal void SetWidgetZoom(int zoom)
    {
        Save(next => next.SetAttributeValue("widgetZoom", Math.Max(75, Math.Min(200, zoom))));
    }
    internal string PluginDirectory { get { return (string)data.Attribute("plugins") ?? ""; } }
    internal void SetPluginDirectory(string directory)
    {
        string full = Path.GetFullPath(directory);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("插件文件夹不存在。");
        Save(next => next.SetAttributeValue("plugins", full));
    }
    internal Point? WidgetLocation
    {
        get
        {
            int? x = (int?)data.Attribute("x"), y = (int?)data.Attribute("y");
            return x.HasValue && y.HasValue ? new Point(x.Value, y.Value) : (Point?)null;
        }
    }
    internal XElement[] Tasks { get { return data.Elements("task").Select(task => new XElement(task)).ToArray(); } }
    internal const string DefaultTab = "default";
    internal string[] Tabs
    {
        get { return new[] { DefaultTab }.Concat(data.Elements("tab").Select(t => (string)t.Attribute("id"))).ToArray(); }
    }
    internal static string TabOf(XElement task) { return (string)task.Attribute("tab") ?? DefaultTab; }
    internal string TabName(string id)
    {
        if (id == null) return "全部";
        if (id == DefaultTab) return (string)data.Attribute("defaultTabName") ?? "默认";
        return data.Elements("tab").Single(t => (string)t.Attribute("id") == id).Value;
    }
    internal string SaveTab(string id, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > 24 || name == "全部" ||
            Tabs.Any(t => t != id && string.Equals(TabName(t), name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("请填写 1–24 个字符，名称不能重复或使用「全部」。");
        string key = id ?? Guid.NewGuid().ToString();
        Save(next =>
        {
            if (id == null) next.Add(new XElement("tab", new XAttribute("id", key), name));
            else if (id == DefaultTab) next.SetAttributeValue("defaultTabName", name);
            else next.Elements("tab").Single(t => (string)t.Attribute("id") == id).Value = name;
        });
        return key;
    }
    internal XElement[] InTab(string id)
    {
        return SortedTasks.Where(t => id == null || TabOf(t) == id).ToArray();
    }
    internal string TaskSort { get { return (string)data.Attribute("taskSort") ?? "time"; } }
    internal void SetTaskSort(string mode)
    {
        Save(next => next.SetAttributeValue("taskSort", mode == "priority" || mode == "tab" ? mode : "time"));
    }
    internal XElement[] SortedTasks
    {
        get
        {
            var tasks = Tasks.OrderBy(IsDone);
            if (TaskSort == "tab")
            {
                var order = Tabs;
                tasks = tasks.ThenBy(t => Array.IndexOf(order, TabOf(t)));
            }
            return (TaskSort == "priority"
                ? tasks.ThenBy(PriorityRank).ThenBy(Deadline)
                : tasks.ThenBy(Deadline).ThenBy(PriorityRank)).ToArray();
        }
    }
    private static int PriorityRank(XElement task)
    {
        string priority = Priority(task);
        return priority == "高" ? 0 : priority == "低" ? 2 : 1;
    }
    private static DateTime Deadline(XElement task)
    {
        DateTime due;
        return DateTime.TryParse((string)task.Attribute("due"), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out due) ? due : DateTime.MaxValue;
    }

    internal WheelAction GetAction(int slot)
    {
        XElement action = data.Elements("wheelAction").FirstOrDefault(item => (int?)item.Attribute("slot") == slot);
        return action == null ? null : new WheelAction((string)action.Attribute("name"), (string)action.Attribute("kind"), action.Value);
    }

    internal void SetAction(int slot, WheelAction action)
    {
        Save(next =>
        {
            next.Elements("wheelAction").Where(item => (int?)item.Attribute("slot") == slot).Remove();
            if (action != null)
                next.Add(new XElement("wheelAction", new XAttribute("slot", slot),
                    new XAttribute("name", action.Name), new XAttribute("kind", action.Kind), action.Target));
        });
    }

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
    internal void Add(string title, string priority = "一般", DateTime? due = null, string notes = null, string tab = DefaultTab)
    {
        Save(next =>
        {
            var task = new XElement("task", new XAttribute("id", Guid.NewGuid()));
            SetDetails(task, title, priority, due, notes, tab);
            next.Add(task);
        });
    }

    internal void Edit(string id, string title, string priority, DateTime? due, string notes, string tab)
    {
        Save(next => SetDetails(Find(next, id), title, priority, due, notes, tab));
    }

    private static void SetDetails(XElement task, string title, string priority, DateTime? due, string notes, string tab)
    {
        task.Value = title;
        task.SetAttributeValue("tab", tab);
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
    internal event Action ActionsChanged;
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
        store.Changed += NotifyActionsChanged;
    }

    private void NotifyActionsChanged() { if (ActionsChanged != null) ActionsChanged(); }

    internal void OpenHome()
    {
        if (home == null || home.IsDisposed) home = new HomePage(store, SetWidget);
        if (!home.Visible) home.Show();
        if (home.WindowState == FormWindowState.Minimized) home.WindowState = FormWindowState.Normal;
        home.Activate();
    }

    internal void ToggleWidget() { SetWidget(!store.WidgetVisible); }

    internal WheelAction GetAction(int slot) { return store.GetAction(slot); }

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
        store.Changed -= NotifyActionsChanged;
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
    private readonly CheckBox autoStart = new CheckBox { Text = "登录 Windows 时自动启动", Dock = DockStyle.Top, Height = 42 };
    private readonly TextBox pluginDirectory = new TextBox { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly NumericUpDown widgetZoom = new NumericUpDown { Minimum = 75, Maximum = 200,
        Increment = 5, Value = 125, Width = 85, AccessibleName = "桌面待办缩放百分比" };
    private readonly Button homeButton;
    private readonly Button settingsButton;
    private readonly Button wheelButton;
    private readonly WheelBindingsPage bindings;
    private readonly Button widgetButton;
    private readonly Button lockButton;
    private readonly FlowLayoutPanel tools;
    private Panel detail;
    private string detailId;
    private bool refreshing;

    internal HomePage(TaskStore store, Action<bool> setWidget)
    {
        Icon = AppIcon.Value;
        this.store = store;
        Text = "工作站 " + ReleaseInfo.Version;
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
        homeButton = NavButton("主页", delegate { Navigate(0); });
        wheelButton = NavButton("轮盘", delegate { Navigate(1); });
        settingsButton = NavButton("设置", delegate { Navigate(2); });
        sidebar.Controls.Add(homeButton);
        sidebar.Controls.Add(wheelButton);
        sidebar.Controls.Add(settingsButton);
        tasks = new TaskPanel(store, OpenTask);
        bindings = new WheelBindingsPage(store);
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
        settings.AutoScroll = true;
        var plugins = new Panel { Dock = DockStyle.Top, Height = 38 };
        var choosePlugins = new Button { Text = "选择文件夹", Dock = DockStyle.Right, Width = 110 };
        plugins.Controls.Add(pluginDirectory);
        plugins.Controls.Add(choosePlugins);
        choosePlugins.Click += delegate
        {
            using (var dialog = new FolderBrowserDialog { Description = "选择放置插件的文件夹", SelectedPath = store.PluginDirectory })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    TaskPanel.TryWrite(delegate { store.SetPluginDirectory(dialog.SelectedPath); });
        };
        autoStart.CheckedChanged += delegate
        {
            if (refreshing) return;
            try { StartupSettings.SetEnabled(autoStart.Checked); }
            catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw;
                MessageBox.Show(this, ex.Message, "无法修改开机自启动", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            RefreshSettings();
        };
        var updates = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 76, FlowDirection = FlowDirection.TopDown };
        var checkUpdate = new Button { Text = "检查更新", AutoSize = true };
        checkUpdate.Click += delegate { ClientUpdates.Check(this, checkUpdate); };
        updates.Controls.Add(new Label { Text = "当前版本 " + ReleaseInfo.Version + " · 从 GitHub Releases 获取更新",
            AutoSize = true });
        updates.Controls.Add(checkUpdate);
        var zoomRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        zoomRow.Controls.Add(new Label { Text = "桌面待办大小（%）", AutoSize = true, Padding = new Padding(0, 5, 0, 0) });
        zoomRow.Controls.Add(widgetZoom);
        widgetZoom.ValueChanged += delegate
        {
            if (refreshing) return;
            TaskPanel.TryWrite(delegate { store.SetWidgetZoom((int)widgetZoom.Value); });
            RefreshSettings();
        };
        settings.Controls.Add(updates);
        settings.Controls.Add(zoomRow);
        settings.Controls.Add(plugins);
        settings.Controls.Add(new Label { Text = "插件文件夹（支持独立 .exe 插件）", Dock = DockStyle.Top, Height = 32 });
        settings.Controls.Add(autoStart);
        settings.Controls.Add(visibility);
        settings.Controls.Add(new Label { Text = "设置", Dock = DockStyle.Top, Height = 45,
            Font = new Font(Font.FontFamily, 17, FontStyle.Bold), ForeColor = TaskPanel.Ink });
        content.Controls.Add(settings);
        content.Controls.Add(bindings);
        content.Controls.Add(tasks);
        content.Controls.Add(tools);
        Controls.Add(content);
        Controls.Add(sidebar);
        store.Changed += RefreshSettings;
        RefreshSettings();
        Navigate(0);
    }

    private static Button NavButton(string text, EventHandler click)
    {
        var button = new Button { Text = text, Width = 118, Height = 40, FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
        button.FlatAppearance.BorderSize = 0;
        button.Click += click;
        return button;
    }

    private void Navigate(int page)
    {
        CloseDetail();
        tasks.Visible = tools.Visible = page == 0;
        bindings.Visible = page == 1;
        if (page == 1) bindings.ShowWheel();
        settings.Visible = page == 2;
        Color selected = Color.FromArgb(50, 73, 103);
        homeButton.BackColor = page == 0 ? selected : Color.Transparent;
        wheelButton.BackColor = page == 1 ? selected : Color.Transparent;
        settingsButton.BackColor = page == 2 ? selected : Color.Transparent;
    }

    private void RefreshSettings()
    {
        refreshing = true;
        visibility.Checked = store.WidgetVisible;
        widgetZoom.Value = store.WidgetZoom;
        pluginDirectory.Text = store.PluginDirectory;
        try { autoStart.Checked = StartupSettings.Enabled; autoStart.Enabled = true; }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw;
            autoStart.Enabled = false;
        }
        widgetButton.Text = store.WidgetVisible ? "隐藏桌面待办" : "显示桌面待办";
        lockButton.Text = store.WidgetLocked ? "解锁桌面位置" : "锁定桌面位置";
        lockButton.Enabled = store.WidgetVisible;
        refreshing = false;
        if (detailId != null && !store.Tasks.Any(task => (string)task.Attribute("id") == detailId))
            Navigate(0);
    }

    internal void OpenTask(XElement task)
    {
        Navigate(0);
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
        var tab = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        string[] ids = store.Tabs;
        tab.Items.AddRange(ids.Select(store.TabName).ToArray());
        tab.SelectedIndex = Math.Max(0, Array.IndexOf(ids, task == null ? tasks.CurrentTab : TaskStore.TabOf(task)));
        AddRow(form, "事件名称", title);
        AddRow(form, "标签页", tab);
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
                if (id == null) store.Add(title.Text.Trim(), (string)priority.SelectedItem, deadline, notes.Text, ids[tab.SelectedIndex]);
                else store.Edit(id, title.Text.Trim(), (string)priority.SelectedItem, deadline, notes.Text, ids[tab.SelectedIndex]);
                Navigate(0);
            });
        };
        back.Click += delegate { Navigate(0); };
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

