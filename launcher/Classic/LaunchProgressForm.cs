namespace GRIDAutosportVR;

// GRID2VR's launch progress window: the current step and elapsed time, shown without taking focus
// from the game. It closes when VR is running; Hide lets the launch continue.
internal sealed class LaunchProgressForm : LauncherForm, ILaunchProgress
{
    private readonly Label step = new() { Name = "LaunchStep", Dock = DockStyle.Top, Height = 92, AutoEllipsis = true };
    private readonly ProgressBar progress = new() { Name = "LaunchProgressBar", Dock = DockStyle.Top, Height = 16, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30 };
    private readonly Label elapsed = new() { Name = "LaunchElapsed", Dock = DockStyle.Top, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label hint = new() { Name = "LaunchHint", Dock = DockStyle.Top, Height = 48 };
    private readonly Button dismiss = new() { Name = "HideLaunchProgress", Dock = DockStyle.Right, Width = 96, DialogResult = DialogResult.Cancel };
    private readonly LaunchProgressState state = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    internal Panel Content { get; } = new() { Dock = DockStyle.Fill, Padding = new Padding(20) };
    internal string Step => step.Text;
    internal bool Stopped => state.Stopped;
    protected override bool ShowWithoutActivation => true;

    internal LaunchProgressForm()
    {
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(480, 290); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        var buttons = new Panel { Dock = DockStyle.Bottom, Height = 40 };
        buttons.Controls.Add(dismiss);
        Content.Controls.Add(hint); Content.Controls.Add(elapsed); Content.Controls.Add(progress); Content.Controls.Add(step); Content.Controls.Add(buttons);
        Controls.Add(Content); CancelButton = dismiss;
        dismiss.Click += (_, _) => Close();
        timer.Tick += (_, _) => elapsed.Text = state.Elapsed;
        Shown += (_, _) => timer.Start();
        Display();
    }

    public void DisplayProgress(LaunchProgress update)
    {
        if (IsDisposed) return;
        state.Take(update);
        if (state.Finished) Close(); else Display();
    }

    private void Display()
    {
        Text = state.Title; step.Text = state.Step; hint.Text = state.Hint; dismiss.Text = state.Dismiss; elapsed.Text = state.Elapsed;
        if (!state.Stopped) return;
        timer.Stop();
        progress.Style = ProgressBarStyle.Continuous; progress.Value = 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}
