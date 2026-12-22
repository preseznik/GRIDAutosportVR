namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

internal enum Palette { Dark, Light, HighContrast }

// The launcher's colours by name. Theme.xaml and the controls use the names dynamically, so changing
// Windows between light, dark and high contrast recolours the open windows.
internal static class Themes
{
    // Bg: pages. Rail: rail, title and bottom bar. Cell: editors. Picked / PickedInk: the chosen segment.
    // Line: edges of editors. Hair: rules between areas. Mute: hints. Off: anything disabled.
    // Edge: an outline only high contrast needs. The flags keep their colours in every palette but
    // the green, which must stand out from the bar.
    private static readonly (string Key, string Dark, string Light, Func<Brush> HighContrast)[] Colours =
    [
        ("Bg", "#1B1A1D", "#F9F7F7", () => SystemColors.WindowBrush),
        ("Rail", "#131215", "#EFEBEB", () => SystemColors.WindowBrush),
        ("Cell", "#28262A", "#FFFFFF", () => SystemColors.WindowBrush),
        ("Hover", "#343136", "#E9E3E4", () => SystemColors.WindowBrush),
        ("Picked", "#343136", "#E9E3E4", () => SystemColors.HighlightBrush),
        ("PickedInk", "#F2EEEF", "#241E20", () => SystemColors.HighlightTextBrush),
        ("Line", "#4F474C", "#B5A6AA", () => SystemColors.WindowTextBrush),
        ("Hair", "#353035", "#DDD4D6", () => SystemColors.WindowTextBrush),
        ("Ink", "#F2EEEF", "#241E20", () => SystemColors.WindowTextBrush),
        ("Mute", "#ADA3A8", "#675C60", () => SystemColors.WindowTextBrush),
        ("Off", "#7F767B", "#8F8488", () => SystemColors.GrayTextBrush),
        ("Red", "#C62828", "#C62828", () => SystemColors.HighlightBrush),
        ("RedHover", "#AA1E1E", "#AA1E1E", () => SystemColors.HighlightBrush),
        ("OnRed", "#FFFFFF", "#FFFFFF", () => SystemColors.HighlightTextBrush),
        ("Accent", "#FF7773", "#B32222", () => SystemColors.HotTrackBrush),
        ("Warn", "#EFBF3F", "#8A6100", () => SystemColors.WindowTextBrush),
        ("Edge", "#00000000", "#00000000", () => SystemColors.WindowTextBrush),
        ("FlagGreen", "#56B877", "#1F7A40", () => Solid("#1F9A50")),
        ("FlagYellow", "#EFBF3F", "#EFBF3F", () => Solid("#EFBF3F")),
        ("FlagRed", "#C62828", "#C62828", () => Solid("#C62828")),
    ];

    public static Palette Current { get; private set; }

    // What Windows asks for now.
    public static Palette Windows =>
        SystemParameters.HighContrast ? Palette.HighContrast
        : Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0 ? Palette.Dark
        : Palette.Light;

    // The application's styles in Windows' colours, following it from now on.
    public static void Install(Application app)
    {
        app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/GRIDAutosportVR;component/Wpf/Theme.xaml", UriKind.Relative)));
        Show(app, Windows);
        // Raised on another thread, also for changes that are not about colours.
        SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() => { if (Current == Palette.HighContrast || Current != Windows) Show(app, Windows); });
    }

    internal static void Show(Application app, Palette palette)
    {
        Current = palette;
        foreach (var (key, dark, light, highContrast) in Colours)
            app.Resources[key] = palette switch { Palette.Dark => Solid(dark), Palette.Light => Solid(light), _ => highContrast() };
    }

    private static SolidColorBrush Solid(string colour)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour));
        brush.Freeze();
        return brush;
    }
}
