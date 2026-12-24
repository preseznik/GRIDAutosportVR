namespace GRIDAutosportVR.Wpf;

using System.ComponentModel;
using System.Windows.Input;

// The download and installation of the cockpit textures. It closes by itself; closing it cancels.
internal sealed partial class TextureWindow : DialogWindow
{
    private readonly TexturePackInstall install;
    private readonly Announcer announcer;
    public TexturePackResult Result { get; private set; } = new(true);

    public TextureWindow(TexturePackInstall install)
    {
        InitializeComponent();
        Title = TexturePackInstall.Title;
        this.install = install; announcer = new(this);
        install.Changed += Display; Display();
        Cancel.Click += (_, _) => install.Cancel();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; install.Cancel(); } };
        Loaded += async (_, _) => { Result = await install.RunAsync(); Close(); };
    }

    private void Display()
    {
        Message.Text = install.Message;
        Progress.Value = install.Percent; Progress.IsIndeterminate = !install.Measured;
        Cancel.IsEnabled = install.CanCancel;
        if (!install.Measured || !install.CanCancel || install.Percent % 25 == 0) announcer.Say(install.Message); // Not every percent.
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!install.Finished) { e.Cancel = true; install.Cancel(); }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e) { install.Changed -= Display; install.Dispose(); base.OnClosed(e); }
}
