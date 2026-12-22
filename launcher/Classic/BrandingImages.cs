namespace GRIDAutosportVR;

// The logo as Windows Forms shows it.
internal static class BrandingImages
{
    // One icon for every launcher window, kept for the life of the process: a window can still be
    // sent WM_DPICHANGED while it closes (the game changing display mode as VR starts), and WinForms
    // then redraws its icon, so a window must never dispose the icon it shows.
    public static Icon Icon => icon.Value;
    private static readonly Lazy<Icon> icon = new(LoadIcon);

    private static Icon LoadIcon()
    {
        using var stream = typeof(BrandingImages).Assembly.GetManifestResourceStream("GRIDAutosportVR.logo.ico") ?? throw new IOException("Launcher icon is missing.");
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }

    public static Bitmap LoadLogo()
    {
        using var stream = typeof(BrandingImages).Assembly.GetManifestResourceStream("GRIDAutosportVR.logo-display.png") ?? throw new IOException("Launcher logo is missing.");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    public static PictureBox Logo(int size)
    {
        var box = new PictureBox { Name = "LauncherLogo", AccessibleName = Branding.Title + " logo", Image = LoadLogo(), Size = new Size(size, size), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 12, 4), TabStop = false };
        box.Disposed += (_, _) => box.Image?.Dispose();
        return box;
    }
}
