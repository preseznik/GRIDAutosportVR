namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

// Starts the new launcher window (--modern).
internal static class ModernLauncher
{
    public static int Run(string? folder, string? probe, string? renderer)
    {
        var app = Create();
        var window = new ModernWindow(folder, probe, renderer);
        // As Windows Forms does for Classic: an error in one action is shown and the window stays open.
        window.ContentRendered += (_, _) => app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            MessageBox.Show(e.Exception.Message, Branding.Title, MessageBoxButton.OK, MessageBoxImage.Error);
        };
        return app.Run(window);
    }

    // The application with its styles, before any window.
    internal static Application Create()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Themes.Install(app);
        Editors.GuardWheel();
        return app;
    }
}

internal static class Artwork
{
    public static BitmapSource Logo => logo.Value;
    public static BitmapSource Icon => icon.Value;
    private static readonly Lazy<BitmapSource> logo = new(() => Load("GRIDAutosportVR.logo-display.png")), icon = new(() => Load("GRIDAutosportVR.logo.ico"));

    // The files Classic uses, inside the exe.
    private static BitmapSource Load(string name)
    {
        using var stream = typeof(Artwork).Assembly.GetManifestResourceStream(name) ?? throw new IOException("Launcher picture is missing: " + name);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        frame.Freeze();
        return frame;
    }
}

// This window as the owner of a Windows Forms one.
internal sealed class FormsOwner(Window window) : System.Windows.Forms.IWin32Window
{
    public nint Handle { get; } = new WindowInteropHelper(window).EnsureHandle();
}

// A page that is still only in Classic.
internal sealed class LaterPage(string title) : ISettingsPage
{
    public string Title => title;
    public FrameworkElement Body { get; } = new Grid();
    public IReadOnlyList<Section> Sections => [];
    public string Lead => $"This page is not in the new launcher yet. Your {title} settings are kept and used as saved. To change them, start the launcher without --modern.";
    public event Action? Edited { add { } remove { } }
    public void Show(Choices choices) { }
    public Choices Apply(Choices choices) => choices;
    public void ShowCatalog(ContentCatalog catalog) { }
    public void ShowState(LauncherActions can, Choices choices) { }
}
