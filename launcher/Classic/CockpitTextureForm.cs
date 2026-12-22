using System.Net.Http;

namespace GRIDAutosportVR;

// Progress window for the download, as GRID2VR's CockpitTextureForm.
internal sealed class CockpitTextureForm : Form
{
    private readonly Label status = new() { Dock = DockStyle.Top, Height = 60, Text = "Preparing cockpit textures…" };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Height = 24 };
    private readonly Button cancel = new() { Text = "Cancel", Dock = DockStyle.Bottom, Height = 32 };
    private readonly CancellationTokenSource cancellation = new();
    private bool finished;
    internal Exception? Failure { get; private set; }

    // localZip: a copy of the pack's ZIP to install instead of downloading it (checked the same way).
    internal CockpitTextureForm(CockpitPackCatalog catalog, string? localZip = null)
    {
        Text = "GRID Autosport VR — Cockpit textures";
        ClientSize = new Size(520, 180);
        Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };
        content.Controls.Add(progress); content.Controls.Add(status); content.Controls.Add(cancel); Controls.Add(content);
        cancel.Click += (_, _) => CancelDownload();
        FormClosing += (_, e) => { if (!finished) { e.Cancel = true; if (cancel.Enabled) CancelDownload(); } };
        Shown += async (_, _) =>
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GRIDAutosportVR-Launcher");
            try
            {
                await CockpitTexturePack.Install(catalog, http, new Progress<TexturePackProgress>(Display), cancellation.Token, localZip);
                DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException) { DialogResult = DialogResult.Cancel; }
            catch (Exception error) { Failure = error; DialogResult = DialogResult.Abort; }
            finally { finished = true; Close(); }
        };
    }

    private void Display(TexturePackProgress update)
    {
        if (finished || IsDisposed) return;
        status.Text = update.Message; progress.Value = Math.Clamp(update.Percent, 0, 100);
        cancel.Enabled = update.CanCancel && !cancellation.IsCancellationRequested;
        progress.Style = update.CanCancel ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
    }

    private void CancelDownload() { cancellation.Cancel(); cancel.Enabled = false; status.Text = "Cancelling download…"; }

    protected override void Dispose(bool disposing)
    {
        if (disposing) cancellation.Dispose();
        base.Dispose(disposing);
    }
}
