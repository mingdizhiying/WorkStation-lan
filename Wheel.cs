using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        using (var wheel = new Wheel())
        {
            int error = wheel.RegisterShortcut();
            if (args.Length == 1 && args[0] == "--check-hotkey")
                return error;
            if (error != 0)
            {
                MessageBox.Show("无法绑定 Ctrl＋Esc 下方键。Windows 错误码：" + error,
                    "工作站轮盘", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return error;
            }
            wheel.ShowTray();
            Application.Run();
            return 0;
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
}

internal sealed class Wheel : Form
{
    private const int HotkeyId = 1;
    private const int None = -1;
    private const int Home = 8;
    private const int ArrowUp = 1, ArrowRight = 2, ArrowDown = 4, ArrowLeft = 8;
    private static readonly int[] NumberSlots = { None, 5, 4, 3, 6, Home, 2, 7, 0, 1 };
    private static readonly string[] Names = { "上", "右上", "右", "右下", "下", "左下", "左", "左上", "首页" };
    private static readonly int[] SlotNumbers = { 8, 9, 6, 3, 2, 1, 4, 7 };
    private readonly Timer timer = new Timer { Interval = 10 };
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly int triggerKey = (int)MapVirtualKey(0x29, 3);
    private bool registered;
    private bool choosing;
    private DateTime openedAt;
    private bool keyboardLocked;
    private int selected = None;
    private int arrows;
    private Point mouseAtReset;
    private bool mouseArmed;
    private Workstation workstation;
    private readonly WheelAction[] actions = new WheelAction[8];
    private readonly Bitmap[] actionIcons = new Bitmap[8];

    internal Wheel()
    {
        Icon = AppIcon.Value;
        Text = "工作站轮盘";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Color.Magenta;
        TransparencyKey = BackColor;
        trayMenu.Items.Add("退出轮盘", null, delegate { Application.ExitThread(); });
        trayMenu.Items.Insert(0, new ToolStripMenuItem("打开工作站", null, delegate { workstation.OpenHome(); }));
        trayMenu.Items.Insert(1, new ToolStripMenuItem("显示或隐藏桌面待办", null,
            delegate { workstation.ToggleWidget(); }));
        trayMenu.Items.Insert(2, new ToolStripMenuItem("重新注册快捷键", null, delegate
        {
            if (registered) UnregisterHotKey(Handle, HotkeyId);
            int error = RegisterShortcut();
            tray.ShowBalloonTip(2000, "轮盘快捷键", error == 0 ? "快捷键已恢复注册。" : "注册失败，错误码：" + error, ToolTipIcon.Info);
        }));
        tray = new NotifyIcon { Icon = AppIcon.Value, Text = Text, ContextMenuStrip = trayMenu };
        tray.DoubleClick += delegate { workstation.OpenHome(); };
        timer.Tick += Tick;
    }

    internal int RegisterShortcut()
    {
        registered = triggerKey != 0 && RegisterHotKey(Handle, HotkeyId, 0x4002, (uint)triggerKey);
        if (!registered) return triggerKey == 0 ? 87 : Marshal.GetLastWin32Error();
        return 0;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId)
        {
            if (!choosing && ControlDown() && IsDown(triggerKey)) OpenWheel();
            return;
        }
        if (choosing && (m.Msg == 0x0101 || m.Msg == 0x0105))
        {
            int flags = unchecked((int)m.LParam.ToInt64());
            if ((flags & (1 << 24)) != 0) arrows &= ~ArrowBit(m.WParam.ToInt32());
        }
        base.WndProc(ref m);
    }

    internal void ShowTray()
    {
        workstation = new Workstation();
        workstation.ActionsChanged += ReloadActions;
        ReloadActions();
        tray.Visible = true;
    }

    private void ReloadActions()
    {
        for (int i = 0; i < actions.Length; i++)
        {
            WheelAction next = workstation.GetAction(i), previous = actions[i];
            if (previous != null && next != null && previous.Kind == next.Kind && previous.Target == next.Target)
            {
                actions[i] = next;
                continue;
            }
            if (actionIcons[i] != null) actionIcons[i].Dispose();
            actionIcons[i] = null;
            actions[i] = next;
            if (next == null || (next.Kind != "app" && next.Kind != "plugin") || !next.IsValid()) continue;
            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(next.Target))
                    if (icon != null) actionIcons[i] = icon.ToBitmap();
            }
            catch (ArgumentException) { }
            catch (System.IO.IOException) { }
            catch (System.ComponentModel.Win32Exception) { }
            catch (UnauthorizedAccessException) { }
        }
        Invalidate();
    }

    private void OpenWheel()
    {
        Point cursor = Cursor.Position;
        Rectangle area = Screen.FromPoint(cursor).WorkingArea;
        uint dpi = GetDpiForSystem();
        IntPtr monitor = MonitorFromPoint(cursor, 2);
        uint xDpi, yDpi;
        if (GetDpiForMonitor(monitor, 0, out xDpi, out yDpi) == 0) dpi = xDpi;
        int size = Math.Min(Math.Min(area.Width, area.Height), (int)Math.Round(PopupWheelPainter.Diameter * dpi / 96.0));
        Bounds = new Rectangle(
            Math.Max(area.Left, Math.Min(cursor.X - size / 2, area.Right - size)),
            Math.Max(area.Top, Math.Min(cursor.Y - size / 2, area.Bottom - size)), size, size);
        ResetSelection();
        arrows = 0;
        choosing = true;
        openedAt = DateTime.UtcNow;
        Show();
        Activate();
        SetForegroundWindow(Handle);
        timer.Start();
    }

    private void ResetSelection()
    {
        keyboardLocked = false;
        mouseAtReset = Cursor.Position;
        mouseArmed = false;
        SelectSlot(None);
    }

    private void Tick(object sender, EventArgs e)
    {
        bool ctrl = ControlDown(), trigger = IsDown(triggerKey);
        if (choosing)
        {
            if (!ctrl || !trigger) Finish(selected);
            else if (GetForegroundWindow() != Handle && (DateTime.UtcNow - openedAt).TotalMilliseconds > 250) Finish(None);
            else if (!keyboardLocked) TrackMouse();
        }
        if (!choosing && !ctrl && !trigger) timer.Stop();
    }

    private void Finish(int slot)
    {
        choosing = false;
        timer.Stop();
        Hide();
        if (slot == Home)
        {
            BeginInvoke((MethodInvoker)delegate { workstation.OpenHome(); });
        }
        else if (slot != None)
        {
            WheelAction action = actions[slot];
            if (action == null)
                tray.ShowBalloonTip(1500, "工作站轮盘", Names[slot] + "尚未绑定动作。", ToolTipIcon.Info);
            else BeginInvoke((MethodInvoker)delegate
            {
                try { action.Run(); }
                catch (System.ComponentModel.Win32Exception ex) { ShowActionError(ex); }
                catch (InvalidOperationException ex) { ShowActionError(ex); }
            });
        }
    }

    private void ShowActionError(Exception ex)
    {
        tray.ShowBalloonTip(3000, "无法运行动作", ex.Message, ToolTipIcon.Warning);
    }

    protected override bool ProcessCmdKey(ref Message m, Keys keyData)
    {
        return HandleKey(m) || base.ProcessCmdKey(ref m, keyData);
    }

    private bool HandleKey(Message m)
    {
        if (!choosing || (m.Msg != 0x0100 && m.Msg != 0x0104)) return false;
        int key = m.WParam.ToInt32();
        if (key == triggerKey) return true;
        int flags = unchecked((int)m.LParam.ToInt64());
        if ((flags & (1 << 30)) != 0) return true;
        if (key == (int)Keys.Escape) { Finish(None); return true; }
        if (key == (int)Keys.Back) { ResetSelection(); return true; }
        int number = NumberFromKey(key, flags);
        if (number > 0 || key == (int)Keys.Enter)
        {
            keyboardLocked = true;
            SelectSlot(key == (int)Keys.Enter ? Home : NumberSlots[number]);
            return true;
        }
        int pressed = ArrowBit(key);
        if (pressed == 0) return false;
        keyboardLocked = true;
        arrows |= pressed;
        switch (arrows)
        {
            case ArrowUp: SelectSlot(0); break;
            case ArrowUp | ArrowRight: SelectSlot(1); break;
            case ArrowRight: SelectSlot(2); break;
            case ArrowRight | ArrowDown: SelectSlot(3); break;
            case ArrowDown: SelectSlot(4); break;
            case ArrowDown | ArrowLeft: SelectSlot(5); break;
            case ArrowLeft: SelectSlot(6); break;
            case ArrowLeft | ArrowUp: SelectSlot(7); break;
        }
        return true;
    }

    private static int ArrowBit(int key)
    {
        switch ((Keys)key)
        {
            case Keys.Up: return ArrowUp;
            case Keys.Right: return ArrowRight;
            case Keys.Down: return ArrowDown;
            case Keys.Left: return ArrowLeft;
            default: return 0;
        }
    }

    private static int NumberFromKey(int key, int flags)
    {
        if (key >= 0x31 && key <= 0x39) return key - 0x30;
        if ((flags & (1 << 24)) != 0) return 0;
        switch ((flags >> 16) & 0xff)
        {
            case 0x47: return 7; case 0x48: return 8; case 0x49: return 9;
            case 0x4b: return 4; case 0x4c: return 5; case 0x4d: return 6;
            case 0x4f: return 1; case 0x50: return 2; case 0x51: return 3;
            default: return 0;
        }
    }

    private void TrackMouse()
    {
        Point cursor = Cursor.Position;
        if (!mouseArmed)
        {
            double dx = cursor.X - mouseAtReset.X, dy = cursor.Y - mouseAtReset.Y;
            double threshold = Width * 4.0 / 220;
            if (dx * dx + dy * dy < threshold * threshold) return;
            mouseArmed = true;
        }
        double x = cursor.X - (Location.X + Width / 2.0);
        double y = cursor.Y - (Top + Height / 2.0);
        double deadZone = Width * 24.0 / 220;
        if (x * x + y * y < deadZone * deadZone) { SelectSlot(None); return; }
        double angle = (Math.Atan2(x, -y) * 180 / Math.PI + 360) % 360;
        if (selected >= 0 && selected < 8 &&
            Math.Abs((angle - selected * 45 + 540) % 360 - 180) <= 27.5) return;
        SelectSlot((int)((angle + 22.5) / 45) % 8);
    }

    private void SelectSlot(int slot)
    {
        if (slot == selected) return;
        selected = slot;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PopupWheelPainter.Draw(e.Graphics, ClientSize, actions, actionIcons, selected);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        Region previous = Region;
        using (var circle = new GraphicsPath())
        {
            float insetX = ClientSize.Width * 12f / PopupWheelPainter.Diameter;
            float insetY = ClientSize.Height * 12f / PopupWheelPainter.Diameter;
            circle.AddEllipse(insetX, insetY, ClientSize.Width - 2 * insetX, ClientSize.Height - 2 * insetY);
            Region = new Region(circle);
        }
        if (previous != null) previous.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (Bitmap icon in actionIcons) if (icon != null) icon.Dispose();
            if (workstation != null) workstation.Dispose();
            if (registered && IsHandleCreated) UnregisterHotKey(Handle, HotkeyId);
            timer.Dispose();
            tray.Dispose();
            trayMenu.Dispose();
        }
        base.Dispose(disposing);
    }

    private static bool ControlDown() { return IsDown((int)Keys.ControlKey); }
    private static bool IsDown(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr handle, int id);
    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
}
