// Ported from GRID2VR/launcher/LauncherWindow.cs (2026-11-10).
using System.Drawing;

namespace GRIDAutosportVR;

// Window preferences have their own file: closing the UI must not save pending
// car/track/graphics edits. Dimensions are client-area pixels at 96 DPI.
// CollapsedSections holds section titles joined by '|'; null keeps every section open. Width, Height
// and Maximized are the Classic window's; Wpf the new window's own. Classic: the launcher opens in the
// Classic window. NoteSeen: the player was told of the new window, or never knew another.
internal sealed record LauncherWindow(int Width = 900, int Height = 720, bool Maximized = false, bool? AdvancedView = null,
    string? CollapsedSections = null, WindowBounds? Wpf = null, bool Classic = false, bool NoteSeen = false)
{
    internal const char SectionSeparator = '|';
    internal bool Valid => Width is >= 320 and <= 8192 && Height is >= 240 and <= 8192 && (CollapsedSections?.Length ?? 0) <= 2048 && (Wpf is null || Wpf.Valid);
    // The view this asks for: saved settings without a preference keep Advanced, new installations start in Simple.
    internal bool ShowsAdvanced => AdvancedView ?? LauncherSettings.HasSavedSettings;
    internal HashSet<string> Collapsed() => [.. (CollapsedSections ?? "").Split(SectionSeparator, StringSplitOptions.RemoveEmptyEntries)];
    internal LauncherWindow WithCollapsed(IEnumerable<string> titles)
    {
        var joined = string.Join(SectionSeparator, titles.Where(t => t.Length > 0 && !t.Contains(SectionSeparator)).Distinct().Order(StringComparer.Ordinal));
        return this with { CollapsedSections = joined.Length == 0 ? null : joined };
    }
    // One section opened or closed. The others stay, also those only the other launcher window has.
    internal LauncherWindow WithCollapsed(string title, bool collapsed)
    {
        var titles = Collapsed();
        if (collapsed) titles.Add(title); else titles.Remove(title);
        return WithCollapsed(titles);
    }
    public Size ClientSizeAtDpi(int dpi, Size available) => new(
        Math.Clamp((int)Math.Round(Width * Math.Max(96, dpi) / 96.0), 1, Math.Max(1, available.Width)),
        Math.Clamp((int)Math.Round(Height * Math.Max(96, dpi) / 96.0), 1, Math.Max(1, available.Height)));
    // This window's preferences at another size.
    internal LauncherWindow Resized(Size size, int dpi)
    {
        var resized = FromClientSize(size, dpi);
        return this with { Width = resized.Width, Height = resized.Height };
    }
    public static LauncherWindow FromClientSize(Size size, int dpi) => new(
        (int)Math.Round(size.Width * 96.0 / Math.Max(96, dpi)),
        (int)Math.Round(size.Height * 96.0 / Math.Max(96, dpi)));
}

// The new window's outer size at 96 DPI (its size before it was maximized).
internal sealed record WindowBounds(int Width, int Height, bool Maximized = false)
{
    internal bool Valid => Width is >= 320 and <= 8192 && Height is >= 240 and <= 8192;
}
