namespace GRIDAutosportVR.Wpf;

// The game, the OpenXR runtime, logs and checks, and the launcher itself.
internal sealed partial class SettingsPage : LauncherPage
{
    public SettingsPage()
    {
        InitializeComponent();
        Include(Runtime);
        Join(SkipIntro, nameof(Choices.SkipIntro), c => c.SkipIntro, (c, value) => c with { SkipIntro = value });
        Join(DiagnosticLogging, nameof(Choices.DiagnosticLogging), c => c.DiagnosticLogging, (c, value) => c with { DiagnosticLogging = value });
        Join(PerformanceDisplay, nameof(Choices.PerformanceDisplay), c => c.PerformanceDisplay, (c, value) => c with { PerformanceDisplay = value });
        Join(ModernInterface, nameof(Choices.ModernInterface), c => c.ModernInterface, (c, value) => c with { ModernInterface = value });

        BrowseGame.Click += (_, _) => Host.ChooseGame();
        LogHistory.Click += (_, _) => Host.Launcher.OpenLogs(Installation.SessionDirectory);
        CheckRuntime.Click += async (_, _) => await Host.Launcher.CheckHeadsetAsync(stereo: false);
        EyeMarkers.Click += async (_, _) => await Host.Launcher.CheckHeadsetAsync(stereo: true);
        HeadsetLogs.Click += (_, _) => Host.Launcher.OpenLogs(Installation.LogDirectory);
        ManageLayers.Click += (_, _) => { Host.Dialogs.LayerBypasses(); Refresh(); };
        UseClassic.Click += (_, _) => Host.Launcher.SwitchLauncher(classic: true);
        LauncherDefaults.Click += (_, _) => Host.Launcher.RestoreDefaults();

        foreach (var (note, text) in new[]
        {
            (GameFolderNote, SettingHelp.GameFolderNotes), (SkipIntroNote, SettingHelp.SkipIntroNotes), (DiagnosticsNote, SettingHelp.DiagnosticsNotes), (LogHistoryNote, SettingHelp.LogHistoryNotes),
            (HeadsetNote, SettingHelp.HeadsetCheckNotes), (CompatibilityNote, SettingHelp.VrCompatibilityNotes), (DefaultsNote, SettingHelp.RestoreDefaultsNotes),
            (UseClassicNote, SettingHelp.UseClassicNotes), (RedStyleNote, SettingHelp.RedStyleNotes),
        }) note.Note = text;
        NoProbe.Text = SettingHelp.NoProbeNotes;
    }

    public override string Title => "Settings";
    public override string Top => "Paths and runtime";
    public override IReadOnlyList<Section> Sections => [DiagnosticsSection, HeadsetSection, CompatibilitySection, PreferencesSection];
    public override string Lead => "Where the game is, how it reaches your headset, and what the launcher records.";

    public override void Refresh() { base.Refresh(); LayerBypasses.Text = VrApiLayers.RememberedSummary(); }

    public override void ShowState(LauncherActions can, Choices choices)
    {
        base.ShowState(can, choices);
        GameFolder.Text = Host.Launcher.GameFolder ?? "";
        BrowseGame.IsEnabled = LauncherDefaults.IsEnabled = can.Idle;
        UseClassic.IsEnabled = can.SwitchLauncher;
        CheckRuntime.IsEnabled = EyeMarkers.IsEnabled = can.CheckHeadset;
        NoProbe.Visibility = Shown(Host.Launcher.ProbePath is null);
    }
}
