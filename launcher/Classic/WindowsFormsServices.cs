namespace GRIDAutosportVR;

// Core's desktop services (DesktopServices) with Windows Forms, for the windows and the session supervisor.
internal sealed class WindowsFormsServices : IDesktopServices
{
    public IHiddenWindow CreateHiddenWindow() => new HiddenWindow();
    public string? KeyName(int virtualKey) => new KeysConverter().ConvertToString((Keys)virtualKey);

    private sealed class HiddenWindow : IHiddenWindow
    {
        private readonly Form form = new() { ShowInTaskbar = false };
        public nint Handle => form.Handle;
        public void HandleMessages() => Application.DoEvents();
        public void Dispose() => form.Dispose();
    }
}
