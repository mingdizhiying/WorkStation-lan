using System;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class StartupSettings
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WorkStation-lan";
    internal static bool Enabled
    {
        get
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath))
                return key != null && !string.IsNullOrEmpty(key.GetValue(ValueName) as string);
        }
    }

    internal static void SetEnabled(bool enabled)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
        {
            if (enabled) key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
            else key.DeleteValue(ValueName, false);
        }
    }
}
