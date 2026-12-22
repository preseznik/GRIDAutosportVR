namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Threading;

// The launch step now and the time so far, shown without taking the focus from the game. It closes
// when VR is running; Hide lets the launch continue.
internal sealed partial class LaunchProgressWindow : DialogWindow, ILaunchProgress
{
    private readonly LaunchProgressState state = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool closed;

    public LaunchProgressWindow()
    {
        InitializeComponent();
        timer.Tick += (_, _) => LaunchElapsed.Text = state.Elapsed;
        Loaded += (_, _) => timer.Start();
        Display();
    }

    public void DisplayProgress(LaunchProgress update)
    {
        if (closed) return;
        state.Take(update);
        if (state.Finished) Close(); else Display();
    }

    private void Display()
    {
        Title = Heading = state.Title;
        LaunchStep.Text = state.Step; LaunchHint.Text = state.Hint; LaunchElapsed.Text = state.Elapsed; HideLaunchProgress.Content = state.Dismiss;
        Flag.Flag = state.Stopped ? LauncherFlag.Red : LauncherFlag.Yellow;
        if (!state.Stopped) return;
        timer.Stop(); LaunchProgressBar.Visibility = Visibility.Collapsed;
    }

    protected override void OnClosed(EventArgs e) { closed = true; timer.Stop(); base.OnClosed(e); }
}
