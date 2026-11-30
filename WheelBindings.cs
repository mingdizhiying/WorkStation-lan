using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed class WheelAction
{
    internal readonly string Name;
    internal readonly string Kind;
    internal readonly string Target;

    internal WheelAction(string name, string kind, string target)
    {
        Name = name;
        Kind = kind;
        Target = target;
    }

    internal bool IsValid()
    {
        Uri address;
        if (Kind == "web")
            return Uri.TryCreate(Target, UriKind.Absolute, out address)
                && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
                && !string.IsNullOrEmpty(address.Host);
        return (Kind == "app" || Kind == "plugin") && File.Exists(Target)
            && Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    internal void Run()
    {
        if (!IsValid()) throw new InvalidOperationException("网址无效或找不到已绑定的应用。");
        var start = new ProcessStartInfo(Target) { UseShellExecute = true };
        if (Kind == "app" || Kind == "plugin") start.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(Target));
        using (Process launched = Process.Start(start)) { }
    }
}

internal sealed class WheelBindingsPage : Panel
{
    private static readonly string[] Directions = { "上", "右上", "右", "右下", "下", "左下", "左", "左上" };
    private static readonly int[] Numbers = { 8, 9, 6, 3, 2, 1, 4, 7 };
    private readonly TaskStore store;
    private readonly Panel overview = new Panel { Dock = DockStyle.Fill };
    private readonly Panel editor = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
    private readonly BindingWheel ring;
    private readonly Label editorTitle = Heading("");
    private readonly Button clear = new Button { Text = "清除绑定", AutoSize = true };
    private int currentSlot;
    private readonly ComboBox kind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox plugin = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Panel pluginPicker = new Panel { Height = 32, Dock = DockStyle.Top, Visible = false };
    private readonly TextBox label = new TextBox { MaxLength = 24 };
    private readonly TextBox target = new TextBox();
    private readonly Label status = new Label { Dock = DockStyle.Top, Height = 42, ForeColor = TaskPanel.Ink };

    internal WheelBindingsPage(TaskStore store)
    {
        this.store = store;
        Dock = DockStyle.Fill;
        Padding = new Padding(24);
        AutoScroll = true;
        ring = new BindingWheel(store, Directions, Numbers, OpenSlot);
        overview.Controls.Add(ring);
        overview.Controls.Add(Heading("轮盘动作绑定"));
        kind.Items.AddRange(new object[] { "打开网页", "启动应用", "插件" });
        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(form, "动作类型", kind);
        AddRow(form, "显示名称", label);
        AddRow(form, "网址或路径", target);
        var refresh = new Button { Text = "刷新插件", Width = 86, Dock = DockStyle.Right };
        pluginPicker.Controls.Add(plugin);
        pluginPicker.Controls.Add(refresh);
        editor.Controls.Add(pluginPicker);
        refresh.Click += delegate { LoadPlugins(); };
        kind.SelectedIndexChanged += delegate
        {
            bool isPlugin = kind.SelectedIndex == 2;
            pluginPicker.Visible = isPlugin;
            target.ReadOnly = isPlugin;
            if (isPlugin) LoadPlugins();
        };
        plugin.SelectedIndexChanged += delegate
        {
            var entry = plugin.SelectedItem as PluginEntry;
            if (entry == null) return;
            target.Text = entry.Path;
            if (label.Text.Trim().Length == 0) label.Text = Path.GetFileNameWithoutExtension(entry.Path);
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38 };
        var save = new Button { Text = "保存绑定", AutoSize = true };
        var browse = new Button { Text = "选择应用", AutoSize = true };
        var back = new Button { Text = "返回轮盘", AutoSize = true };
        buttons.Controls.AddRange(new Control[] { save, clear, browse, back });
        back.Click += delegate { ShowWheel(); };
        save.Click += delegate { Save(); };
        clear.Click += delegate
        {
            TaskPanel.TryWrite(delegate { store.SetAction(currentSlot, null); ShowWheel(); });
        };
        browse.Click += delegate
        {
            if (kind.SelectedIndex == 2) { LoadPlugins(); plugin.Focus(); return; }
            using (var dialog = new OpenFileDialog { Filter = "Windows 应用 (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true })
                if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    kind.SelectedIndex = 1;
                    target.Text = dialog.FileName;
                    if (label.Text.Trim().Length == 0) label.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
                }
        };
        editor.Controls.Add(status);
        editor.Controls.Add(buttons);
        editor.Controls.Add(form);
        editor.Controls.Add(editorTitle);
        Controls.Add(editor);
        Controls.Add(overview);
        ShowWheel();
    }

    private static Label Heading(string text)
    {
        return new Label { Text = text, Dock = DockStyle.Top, Height = 46,
            Font = new Font("Microsoft YaHei UI", 17, FontStyle.Bold), ForeColor = TaskPanel.Ink };
    }

    internal void ShowWheel()
    {
        editor.Hide();
        ring.Reload();
        overview.Show();
    }

    private static void AddRow(TableLayoutPanel form, string caption, Control field)
    {
        int row = form.RowCount++;
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        field.Dock = DockStyle.Top;
        field.AccessibleName = caption;
        form.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 6, 0, 7) }, 0, row);
        form.Controls.Add(field, 1, row);
    }

    private void OpenSlot(int slot)
    {
        currentSlot = slot;
        WheelAction action = store.GetAction(slot);
        editorTitle.Text = (action == null ? "绑定动作" : "编辑动作") + " · " + Directions[slot] + " · " + Numbers[slot];
        kind.SelectedIndex = action == null ? 0 : action.Kind == "plugin" ? 2 : action.Kind == "app" ? 1 : 0;
        label.Text = action == null ? "" : action.Name;
        target.Text = action == null ? "" : action.Target;
        if (kind.SelectedIndex == 2) LoadPlugins();
        clear.Enabled = action != null;
        if (kind.SelectedIndex != 2) status.Text = "";
        overview.Hide();
        editor.Show();
        label.Focus();
    }

    private void Save()
    {
        string actionKind = kind.SelectedIndex == 2 ? "plugin" : kind.SelectedIndex == 1 ? "app" : "web";
        var action = new WheelAction(label.Text.Trim(), actionKind, target.Text.Trim());
        if (action.Kind == "plugin" && !PluginEntry.IsInDirectory(action.Target, store.PluginDirectory))
        {
            status.Text = "请从设置的插件文件夹中选择插件。";
            return;
        }
        if (action.Name.Length == 0 || !action.IsValid())
        {
            status.Text = "请填写名称，并输入 HTTP/HTTPS 网址或选择有效的 .exe 文件。";
            return;
        }
        TaskPanel.TryWrite(delegate { store.SetAction(currentSlot, action); ShowWheel(); });
    }

    private void LoadPlugins()
    {
        string selected = target.Text;
        plugin.Items.Clear();
        if (string.IsNullOrEmpty(store.PluginDirectory) || !Directory.Exists(store.PluginDirectory))
        {
            target.Clear();
            status.Text = "请先在设置中选择有效的插件文件夹。";
            return;
        }
        try
        {
            foreach (string path in Directory.GetFiles(store.PluginDirectory, "*.exe", SearchOption.TopDirectoryOnly))
            {
                var entry = new PluginEntry(path);
                plugin.Items.Add(entry);
                if (string.Equals(path, selected, StringComparison.OrdinalIgnoreCase)) plugin.SelectedItem = entry;
            }
            if (plugin.SelectedIndex < 0) target.Clear();
            status.Text = plugin.Items.Count == 0 ? "文件夹中没有 .exe 插件。" : "请选择插件，保存后绑定到当前槽位。";
        }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
            target.Clear();
            status.Text = "无法读取插件文件夹。" + ex.Message;
        }
    }
}

internal sealed class PluginEntry
{
    internal readonly string Path;
    internal PluginEntry(string path) { Path = path; }
    public override string ToString() { return System.IO.Path.GetFileNameWithoutExtension(Path); }
    internal static bool IsInDirectory(string file, string directory)
    {
        if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(directory)) return false;
        return string.Equals(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)).TrimEnd(System.IO.Path.DirectorySeparatorChar),
            System.IO.Path.GetFullPath(directory).TrimEnd(System.IO.Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
    }
}
