namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Starts the new launcher window.
internal static class ModernLauncher
{
    // The window was on the screen. An error before that leaves Run, and Program opens Classic instead.
    public static bool Opened { get; private set; }

    public static int Run(string? folder, string? probe, string? renderer)
    {
        try
        {
            var app = Create();
            var window = new ModernWindow(folder, probe, renderer);
            window.ContentRendered += (_, _) => { if (!Opened) { Opened = true; TellErrors(app, window); } };
            return app.Run(window);
        }
        catch when (!Opened)
        {
            // Closes what is half open: the same thread goes on with Classic.
            try { Dispatcher.CurrentDispatcher.InvokeShutdown(); } catch (Exception) { }
            throw;
        }
    }

    // As Windows Forms does for Classic: an error in one action is shown and the window stays open.
    // One at a time: what fails again and again, as a timer may, does not pile up messages.
    private static void TellErrors(Application app, ModernWindow window)
    {
        var telling = false;
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            if (telling) return;
            telling = true;
            try { window.Dialogs.Tell(e.Exception.Message, Branding.Title); } finally { telling = false; }
        };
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
