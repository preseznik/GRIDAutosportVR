namespace GRIDAutosportVR.Wpf;

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

// The screen a window is on. Each has its own scaling, and SystemParameters knows only the main one's.
internal static class Screens
{
    internal static (Rect Work, double Scale)? Pretended; // Self-tests, in place of a screen this PC does not have.

    // Its room without the taskbar in pixels, and how many of them make one unit of the layout.
    internal static (Rect Work, double Scale) Of(Window window)
    {
        if (Pretended is { } screen) return screen;
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        const uint nearest = 2;
        if (GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(window).Handle, nearest), ref info) && info.Work is var work && work.Right > work.Left && work.Bottom > work.Top)
            return (new(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top), scale);
        return (Rect.Transform(SystemParameters.WorkArea, new Matrix(scale, 0, 0, scale, 0, 0)), scale);
    }

    // The same room in units of the layout.
    internal static Size Room(Window window) => Of(window) is var screen ? new(screen.Work.Width / screen.Scale, screen.Work.Height / screen.Scale) : default;

    // A window that opens larger than its screen shrinks to it, in its middle.
    internal static void Contain(Window window)
    {
        var (work, scale) = Of(window); var room = Room(window);
        if (window.WindowState != WindowState.Normal || window.Width <= room.Width && window.Height <= room.Height) return;
        window.Width = Math.Min(window.Width, room.Width); window.Height = Math.Min(window.Height, room.Height);
        const uint noSizeOrderActivation = 1 | 4 | 16;
        SetWindowPos(new WindowInteropHelper(window).Handle, 0, (int)(work.Left + (work.Width - window.Width * scale) / 2), (int)(work.Top + (work.Height - window.Height * scale) / 2), 0, 0, noSizeOrderActivation);
    }

    private struct Edges { public int Left, Top, Right, Bottom; }
    private struct MonitorInfo { public int Size; public Edges Whole, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint otherwise);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
