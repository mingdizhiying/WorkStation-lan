using System.Drawing;
using System.Reflection;

internal static class AppIcon
{
    internal static readonly Icon Value = Load();
    internal static readonly Bitmap Brand = LoadBrand();

    private static Bitmap LoadBrand()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WorkStation.Brand"))
        using (var image = new Bitmap(stream))
            return new Bitmap(image);
    }

    private static Icon Load()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WorkStation.Icon"))
        using (var icon = new Icon(stream))
            return (Icon)icon.Clone();
    }
}
