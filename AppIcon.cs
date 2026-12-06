using System.Drawing;
using System.Reflection;

internal static class AppIcon
{
    internal static readonly Icon Value = Load();

    private static Icon Load()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WorkStation.Icon"))
        using (var icon = new Icon(stream))
            return (Icon)icon.Clone();
    }
}
