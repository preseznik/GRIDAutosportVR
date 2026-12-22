namespace GRIDAutosportVR;

// Progress window for the download, as GRID2VR's CockpitTextureForm.
internal sealed class CockpitTextureForm : Form
{
    private readonly Label status = new() { Dock = DockStyle.Top, Height = 60 };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Height = 24 };
    private readonly Button cancel = new() { Text = "Cancel", Dock = DockStyle.Bottom, Height = 32 };
    private readonly TexturePackInstall install;
    internal TexturePackResult Result { get; private set; } = new(true);

    // localZip: a copy of the pack's ZIP to install instead of downloading it (checked the same way).
    internal CockpitTextureForm(CockpitPackCatalog catalog, string? localZip = null)
    {
        install = new(catalog, localZip);
        Text = TexturePackInstall.Title;
        ClientSize = new Size(520, 180);
        Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };
        content.Controls.Add(progress); content.Controls.Add(status); content.Controls.Add(cancel); Controls.Add(content);
        cancel.Click += (_, _) => install.Cancel();
        FormClosing += (_, e) => { if (!install.Finished) { e.Cancel = true; install.Cancel(); } };
        install.Changed += Display; Display();
        Shown += async (_, _) => { Result = await install.RunAsync(); Close(); };
    }

    private void Display()
    {
        status.Text = install.Message; progress.Value = install.Percent; cancel.Enabled = install.CanCancel;
        progress.Style = install.Measured ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) install.Dispose();
        base.Dispose(disposing);
    }
}
