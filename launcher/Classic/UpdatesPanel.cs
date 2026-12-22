using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace GRIDAutosportVR;

// Help / About -> updates, ported from GRID2VR (launcher/UpdatesPanel.cs).
internal sealed class UpdatesPanel : UserControl
{
    private readonly CheckBox startup = new() { Name = "CheckUpdatesAtStartup", Text = "Check for updates at startup", AutoSize = true };
    private readonly CheckBox experimental = new() { Name = "IncludeExperimental", Text = "Include experimental releases", AutoSize = true };
    private readonly Label status = new() { Name = "UpdateStatus", AutoSize = true };
    private readonly Button check = new() { Name = "CheckUpdates", Text = "Check for updates", AutoSize = true };
    private readonly Button install = new() { Name = "InstallUpdate", Text = "Download and install…", AutoSize = true, Enabled = false };
    private readonly Button cancel = new() { Text = "Cancel download", AutoSize = true, Visible = false };
    private readonly Button notes = new() { Text = "Release notes", AutoSize = true, Enabled = false };
    private readonly Button stable = new() { Text = "Return to stable…", AutoSize = true, Visible = BuildInfo.Channel == "Experimental" };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Visible = false };
    private readonly HttpClient http = Updates.CreateClient();
    private readonly Func<bool, CancellationToken, Task<AppRelease?>> checkForRelease;
    private readonly string? gameFolder;
    private CancellationTokenSource? operation;
    private AppRelease? release;
    private bool sessionIdle, initializing, returningStable;
    public event Action<AppRelease?>? UpdateAvailable;
    public AppRelease? AvailableUpdate => returningStable ? null : release;

    public UpdatesPanel(string? gameFolder, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null)
    {
        this.gameFolder = gameFolder;
        checkForRelease = releaseCheck ?? ((preview, token) => new Updates(http).Check(preview, token));
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Dock = DockStyle.Top; Name = "Updates";
        var layout = new VerticalStack(); Controls.Add(layout);
        layout.Controls.Add(startup);
        layout.Controls.Add(experimental);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        actions.Controls.AddRange([check, install, notes, stable, cancel]); layout.Controls.Add(actions); layout.Controls.Add(status); layout.Controls.Add(progress);
        status.Text = "Check GitHub Releases for a newer version. No GitHub account is needed.\nClose the game before updating. Your settings are kept.";
        layout.SizeChanged += (_, _) => status.MaximumSize = new(Math.Max(1, layout.Width - 10), 0);
        check.Click += async (_, _) => await Check(); install.Click += async (_, _) => await Download();
        cancel.Click += (_, _) => operation?.Cancel();
        notes.Click += (_, _) => { if (release is not null) Process.Start(new ProcessStartInfo(release.Page.AbsoluteUri) { UseShellExecute = true }); };
        stable.Click += async (_, _) => await ReturnStable();
        startup.CheckedChanged += (_, _) => Save();
        experimental.CheckedChanged += async (_, _) => { if (initializing) return; SetRelease(null); Save(); await Check(); };
    }
    public async Task Start(bool forceCheck)
    {
        try
        {
            var prefs = UpdatePreferences.Load();
            initializing = true;
            try { startup.Checked = prefs.CheckAtStartup; experimental.Checked = prefs.Experimental; }
            finally { initializing = false; }
            if (forceCheck) await Check();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { if (!IsDisposed) status.Text = ex.Message; }
    }
    private void Save()
    {
        if (initializing) return;
        try { new UpdatePreferences(startup.Checked, experimental.Checked).Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = ex.Message; }
    }
    public void SetIdle(bool idle) { sessionIdle = idle; Enable(); }
    internal void SetRelease(AppRelease? value)
    {
        if (IsDisposed) return;
        release = value; returningStable = false;
        status.Text = release is null ? "You have the latest available release." : $"Update available: {release.Tag}" + (release.Installer is null ? ". No verified installer is attached; open GitHub Releases." : ". Ready to download.");
        Enable(); UpdateAvailable?.Invoke(release);
    }
    private void Enable()
    {
        check.Enabled = experimental.Enabled = operation is null;
        notes.Enabled = operation is null && release is not null;
        stable.Enabled = sessionIdle && operation is null;
        install.Enabled = sessionIdle && operation is null && release?.Installer is not null;
    }
    private async Task Check()
    {
        if (IsDisposed || operation is not null) return;
        operation = new(); Enable(); status.Text = "Checking GitHub…";
        var token = operation.Token;
        returningStable = false;
        try { var result = await checkForRelease(experimental.Checked, token); if (!IsDisposed && !token.IsCancellationRequested) SetRelease(result); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException or InvalidOperationException)
        { if (!IsDisposed) { SetRelease(null); status.Text = "Update check failed: " + ex.Message; } }
        finally { operation.Dispose(); operation = null; if (!IsDisposed) Enable(); }
    }
    private async Task ReturnStable()
    {
        if (operation is not null || !sessionIdle) return;
        operation = new(); Enable(); status.Text = "Finding the latest Stable release…";
        try
        {
            var candidate = await new Updates(http).Check(false, operation.Token, allowOlder: true);
            if (IsDisposed) return;
            if (candidate?.Installer is null) throw new IOException("No verified Stable installer is available yet.");
            if (MessageBox.Show(this, $"Install Stable {candidate.Tag}? This may be an older version. Your settings are kept.", "Return to stable", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            release = candidate; returningStable = true; status.Text = "Stable release selected. Choose Download and install to continue.";
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or JsonException or TaskCanceledException) { if (!IsDisposed) status.Text = ex.Message; }
        finally { operation.Dispose(); operation = null; if (!IsDisposed) Enable(); }
    }
    private async Task Download()
    {
        if (operation is not null || release?.Installer is not { } asset || !sessionIdle) return;
        using var pause = new DataCleanup.Pause(); // Includes the handoff to Setup.
        operation = new(); Enable(); progress.Value = 0; progress.Visible = cancel.Visible = true; status.Text = "Downloading " + release.Tag + "…";
        try
        {
            var token = operation.Token;
            var reporting = new Progress<int>(p => { if (!IsDisposed) progress.Value = Math.Clamp(p, 0, 100); });
            var file = await Task.Run(() => new Updates(http).Download(asset, reporting, token), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (!sessionIdle) throw new IOException("Download verified. Finish the session before installing.");
            var previous = UpdatePreferences.Load();
            if (returningStable) new UpdatePreferences(previous.CheckAtStartup, false).Save();
            try { Updates.Install(file, asset, gameFolder); }
            catch { if (returningStable) previous.Save(); throw; }
            // The installer replaces the launcher; closing it releases its files (the installer waits for it).
            Application.Exit();
        }
        catch (OperationCanceledException) { if (!IsDisposed) status.Text = "Download cancelled."; }
        catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { if (!IsDisposed) status.Text = ex.Message; }
        finally { operation.Dispose(); operation = null; if (!IsDisposed) { progress.Visible = cancel.Visible = false; Enable(); } }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { operation?.Cancel(); http.Dispose(); }
        base.Dispose(disposing);
    }
}
