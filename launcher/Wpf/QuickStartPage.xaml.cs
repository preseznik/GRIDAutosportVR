namespace GRIDAutosportVR.Wpf;

// The Simple view: the essentials on one page. Its editors are the Advanced pages' own.
internal sealed partial class QuickStartPage : LauncherPage
{
    private string lead = "";

    public QuickStartPage()
    {
        InitializeComponent();
        Include(Event, Runtime, Preset, Shortcuts, Driving);
        Event.Notes = SettingHelp.QuickPlayNotes; Preset.Notes = SettingHelp.QuickPerformanceNotes; SimpleNote.Note = SettingHelp.SimpleViewNotes;
        VrRenderScale.Range(RenderScale.Minimum, RenderScale.Maximum);
        Join(VrRenderScale, nameof(Choices.VrRenderScale), c => c.VrRenderScale, (c, value) => c with { VrRenderScale = (int)value });
        Join(HudShow, nameof(Choices.HudShow), c => c.HudShow, (c, value) => c with { HudShow = value });
        SeatAdjustment.Click += (_, _) => Host.ShowSetting("Seat position");
    }

    public override string Title => "Quick start";
    public override string Top => "Play";
    public override IReadOnlyList<Section> Sections => [PerformanceSection, ComfortSection];
    public override string Lead => lead;

    public override void ShowState(LauncherActions can, Choices choices)
    {
        base.ShowState(can, choices);
        lead = can.SessionSummary;
        SeatAdjustment.IsEnabled = can.Seat;
    }
}
