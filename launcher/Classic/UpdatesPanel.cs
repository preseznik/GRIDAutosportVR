namespace GRIDAutosportVR;

// Help / About -> updates (LauncherUpdates), laid out as GRID2VR's.
internal sealed class UpdatesPanel : UserControl
{
    private readonly CheckBox startup = new() { Name = "CheckUpdatesAtStartup", Text = LauncherUpdates.StartupLabel, AutoSize = true };
    private readonly CheckBox experimental = new() { Name = "IncludeExperimental", Text = LauncherUpdates.ExperimentalLabel, AutoSize = true };
    private readonly Label status = new() { Name = "UpdateStatus", AutoSize = true };
    private readonly Button check = new() { Name = "CheckUpdates", Text = "Check for updates", AutoSize = true };
    private readonly Button install = new() { Name = "InstallUpdate", Text = "Download and install…", AutoSize = true, Enabled = false };
    private readonly Button cancel = new() { Text = "Cancel download", AutoSize = true, Visible = false };
    private readonly Button notes = new() { Text = "Release notes", AutoSize = true, Enabled = false };
    private readonly Button stable = new() { Text = "Return to stable…", AutoSize = true, Visible = LauncherUpdates.OffersStable };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Top, Visible = false };
    private readonly LauncherUpdates updates;
    private bool showing;
    public AppRelease? AvailableUpdate => updates.Available;

    public UpdatesPanel(string? gameFolder, bool sessionIdle, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null)
    {
        updates = new(gameFolder, sessionIdle, releaseCheck)
        {
            Confirm = (question, title) => MessageBox.Show(this, question, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes,
            CloseLauncher = Application.Exit,
        };
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Dock = DockStyle.Top; Name = "Updates";
        var layout = new VerticalStack(); Controls.Add(layout);
        layout.Controls.Add(startup);
        layout.Controls.Add(experimental);
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        actions.Controls.AddRange([check, install, notes, stable, cancel]); layout.Controls.Add(actions); layout.Controls.Add(status); layout.Controls.Add(progress);
        layout.SizeChanged += (_, _) => status.MaximumSize = new(Math.Max(1, layout.Width - 10), 0);
        check.Click += async (_, _) => await updates.CheckAsync(); install.Click += async (_, _) => await updates.InstallAsync();
        cancel.Click += (_, _) => updates.CancelDownload();
        notes.Click += (_, _) => updates.OpenNotes();
        stable.Click += async (_, _) => await updates.ReturnToStableAsync();
        startup.CheckedChanged += (_, _) => { if (!showing) updates.AtStartup(startup.Checked); };
        experimental.CheckedChanged += async (_, _) => { if (!showing) await updates.IncludeExperimentalAsync(experimental.Checked); };
        updates.Changed += Display; Display();
    }

    public Task Start(bool forceCheck) => updates.StartAsync(forceCheck);

    private void Display()
    {
        showing = true;
        try { startup.Checked = updates.CheckAtStartup; experimental.Checked = updates.Experimental; }
        finally { showing = false; }
        status.Text = updates.Status;
        check.Enabled = experimental.Enabled = updates.CanCheck;
        notes.Enabled = updates.CanReadNotes; stable.Enabled = updates.CanReturnToStable; install.Enabled = updates.CanInstall;
        progress.Visible = cancel.Visible = updates.Downloading; progress.Value = updates.Percent;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) updates.Dispose();
        base.Dispose(disposing);
    }
}
