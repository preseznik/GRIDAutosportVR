namespace GRIDAutosportVR;

// The two things the launcher's logic needs from a UI framework. Program sets them before any
// command-line mode or window runs (WindowsFormsServices).
internal interface IDesktopServices
{
    // A window that is never shown. DirectInput needs a window handle, also in the session supervisor,
    // which has no other window. Created, used and disposed on one STA thread.
    IHiddenWindow CreateHiddenWindow();
    // A keyboard key's name in the display language, or null.
    string? KeyName(int virtualKey);
}

internal interface IHiddenWindow : IDisposable
{
    nint Handle { get; }
    void HandleMessages();
}

internal static class DesktopServices
{
    private static IDesktopServices? current;
    internal static IDesktopServices Current
    {
        get => current ?? throw new InvalidOperationException("The launcher's desktop services are not set.");
        set => current = value;
    }
}
