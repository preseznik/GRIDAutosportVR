namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

// What LauncherController sees of the new window, and the window showing the launcher's state.
internal sealed partial class ModernWindow : ILauncherView, IPageHost
{
    private LauncherActions can = new();
    private string notice = "";
    private bool lastDesktop;                // The launch, or the last one, is one on the desktop.

    Choices ILauncherView.Choices => current;
    public string Notice { get => notice; set { notice = value; if (launcher is not null) ShowStatus(); } }
    bool ILauncherView.CapturingShortcut => capturing;
    bool ILauncherView.IsClosed => closed;
    nint ILauncherView.WindowHandle => new WindowInteropHelper(this).EnsureHandle();

    void ILauncherView.StateChanged() => ShowState();

    void ILauncherView.ShowChoices(Choices choices) { Presets.ForgetUndo(); Show(choices); }
    void ILauncherView.ShowCatalog(ContentCatalog catalog) { foreach (var each in AllPages) each.ShowCatalog(catalog); }
    void ILauncherView.ShowHudPlacement(HudPlacement hud) => Show(current.WithHud(hud));
    void ILauncherView.ShowDeviceButtons(DrivingBinding? recenter, DrivingBinding? flatScreen) => Show(current with { RecenterDevice = recenter, FlatDevice = flatScreen });
    void ILauncherView.ShowHeadset() => nextLaunch.ShowSettings(launcher.Headset, current);
    void ILauncherView.SessionEnded() { ShowSavedState(); page.Refresh(); }

    // Choices that no editor made.
    private void Show(Choices choices)
    {
        current = choices;
        page.Show(choices);
        ShowState();
    }

    // ==== For the pages ====

    LauncherController IPageHost.Launcher => launcher;
    GraphicsPresetEditor IPageHost.Presets => Presets;
    Dialogs IPageHost.Dialogs => Dialogs;
    Choices IPageHost.Choices => current;
    nint IPageHost.Handle => new WindowInteropHelper(this).EnsureHandle();
    void IPageHost.ShowSetting(string section) => ShowSetting(section);
    void IPageHost.CareerChanged() { ShowCareer(); ShowState(); }

    void IPageHost.Change(Choices choices, string? message)
    {
        Show(choices);
        launcher.ChoiceEdited();
        if (message is not null) Notice = message;
    }

    public void ChooseGame() { if (Dialogs.GameFolder(launcher.GameFolder) is { } folder) launcher.ChooseGame(folder); }

    // The last session's frame rate and the selected career, which change outside this window.
    private void ShowSavedState() { nextLaunch.ShowLast(VrPerformance.Load()); ShowCareer(); }

    private void ShowCareer()
    {
        try { nextLaunch.ShowCareer(ProfileService.Open().SelectedName(), null); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        { nextLaunch.ShowCareer(null, error.Message); }
    }

    ILaunchProgress ILauncherView.OpenLaunchProgress() => Dialogs.LaunchProgress();
    bool ILauncherView.ConfirmMissingControllers(string question) => Dialogs.Confirm(question, "Driving controls");
    VrLayerRecoveryChoice ILauncherView.ConfirmLayerRecovery(VrLayerRecovery recovery) => Dialogs.LayerRecovery(recovery);
    TexturePackResult ILauncherView.InstallCockpitTextures(CockpitPackCatalog pack, string? localZip) => Dialogs.InstallTextures(pack, localZip);

    UnsavedAnswer ILauncherView.AskAboutUnsaved() => Dialogs.Unsaved();
    // The player knows both windows now.
    void ILauncherView.RememberLauncher(bool classic) { preferences = Sized(preferences) with { Classic = classic, NoteSeen = true }; LauncherSettings.SaveWindow(preferences); }
    void ILauncherView.CloseForOther() { switching = true; Close(); } // Saved already, and the other launcher reads the file now.

    private void ShowState() { if (launcher is not null) ShowState(launcher.Actions()); } // The pages fill themselves before the launcher exists.

    internal void ShowState(LauncherActions actions)
    {
        can = actions;
        var running = launcher.LaunchStatus is { Stage: VrLaunchStatus.Running };
        if (launcher.Supervising) lastDesktop = launcher.DesktopSession;

        page.ShowState(can, current);
        PageLead.Text = page.Lead;

        LaunchVr.IsEnabled = can.LaunchVr;
        LaunchVr.Content = launcher.Supervising && !launcher.DesktopSession && !running ? "Launching…" : "Launch VR";
        LaunchVr.ToolTip = can.LaunchVr ? "Check the headset, add the VR files and start the game. The files are removed when the game exits." : can.VrDescription;
        LaunchDesktop.IsEnabled = can.LaunchDesktop;
        LaunchDesktop.ToolTip = can.LaunchDesktop
            ? "Start the game on the desktop: the unmodified game for Normal, or the selected Practice or Race. Session files are removed when the game exits." : can.DesktopDescription;
        SaveSettings.IsEnabled = can.Save;
        EndSession.Visibility = can.SessionRunning ? Visibility.Visible : Visibility.Collapsed;
        EndSession.IsEnabled = can.EndSession;
        nextLaunch.RefreshHeadset.IsEnabled = can.CheckHeadset;
        nextLaunch.ShowSettings(launcher.Headset, current);
        ShowStatus();
    }

    // The flag, its two lines, the launch steps and the panel at the top of the page.
    private void ShowStatus()
    {
        var failed = can.Flag == LauncherFlag.Red;
        StatusFlag.Flag = can.Flag;
        SessionStatus.Text = can.Headline;
        SessionNotice.Text = StatusLine();
        SessionNotice.ToolTip = notice.Length > 0 ? notice : null;
        var steps = launcher.Supervising ? LaunchSteps.For(launcher.LaunchStage, can.Detail, lastDesktop)
            : failed && launcher.LaunchStage != VrLaunchStatus.Running ? LaunchSteps.For(launcher.LaunchStage, "", lastDesktop, failed: true) : null;
        nextLaunch.ShowLaunch(lastDesktop ? "This launch" : "This VR launch", steps, launcher.Supervising ? notice : "", failed);
        ShowAttention(failed);
        statusAnnouncer.Say(Attention.Visibility == Visibility.Visible ? AttentionTitle.Text + ". " + AttentionText.Text : SessionStatus.Text + ". " + SessionNotice.Text);
    }

    // The bar's second line: the launcher's last message, unless the state itself says more.
    private string StatusLine() =>
        launcher.Supervising || can.Flag == LauncherFlag.Red || notice.Length == 0 ? can.Detail
        : can.Flag != LauncherFlag.Yellow || can.Detail.Length == 0 || can.Detail.Contains(notice, StringComparison.Ordinal) || notice.Contains(can.Detail, StringComparison.Ordinal) ? notice
        : can.Detail + " " + notice;

    private void ShowAttention(bool failed)
    {
        var restore = can.Recover || launcher.RecoveryError is not null;
        var (title, text, action, run) =
            restore ? ("GRID Autosport files still need restoring", launcher.RecoveryError ?? "The last VR session was interrupted. Restore the original files before you launch.", "Restore original files", (Action)(async () => await launcher.RecoverAsync()))
            : can.ChooseGame ? ("Choose your game folder", launcher.GameFolder is null ? "The launcher did not find GRID Autosport on this PC." : can.Detail, "Choose folder…", ChooseGame)
            : failed ? (can.Headline, notice, "Open logs", () => launcher.OpenLogs())
            : ("", "", "", () => { });
        attention = run;
        Attention.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NewLauncher.Visibility = !preferences.NoteSeen && title.Length == 0 && !launcher.Supervising ? Visibility.Visible : Visibility.Collapsed;
        NewLauncherClassic.IsEnabled = can.SwitchLauncher;
        if (title.Length == 0) return;
        Attention.SetResourceReference(Border.BorderBrushProperty, failed ? "Red" : "Warn");
        AttentionFlag.Flag = failed ? LauncherFlag.Red : LauncherFlag.Yellow;
        AttentionTitle.Text = title; AttentionText.Text = text;
        AttentionAction.Content = action; AttentionAction.IsEnabled = !restore || can.Recover;
    }
}
