namespace GRIDAutosportVR.Wpf;

using System.Globalization;

// What the next launch starts, and how hard Practice and Race are.
internal sealed partial class SessionPage : LauncherPage
{
    private string lead = "";

    public SessionPage()
    {
        InitializeComponent();
        Include(Event);
        Transmission.Fill(Difficulty.Transmissions);
        AiDifficulty.Fill(Difficulty.AiLevels.Select((label, level) => (Number(level), label)));
        Damage.Fill([("full", "Full"), ("visual", "Visual only")]);
        Flashbacks.Fill(Enumerable.Range(0, Difficulty.MaxFlashbacks + 1).Select(count => (Number(count), Difficulty.FlashbackLabel(count))));
        DifficultyNote.Note = SettingHelp.DifficultyNotes; TransmissionNote.Note = SettingHelp.TransmissionNotes;
        BeforeVrNote.Note = SettingHelp.BeforeVrNotes; LaunchVrNote.Note = SettingHelp.LaunchVrNotes; BeforeLaunchNote.Note = SettingHelp.BeforeLaunchNotes;

        Join(LauncherDifficulty, nameof(Choices.LauncherDifficulty), c => c.LauncherDifficulty, (c, value) => c with { LauncherDifficulty = value });
        Join(Transmission, nameof(Choices.Transmission), c => c.Transmission, (c, value) => c with { Transmission = value });
        Join(AiDifficulty, nameof(Choices.AiDifficulty), c => Number(c.AiDifficulty), (c, value) => c with { AiDifficulty = Number(value) });
        Join(Damage, nameof(Choices.FullDamage), c => c.FullDamage ? "full" : "visual", (c, value) => c with { FullDamage = value != "visual" });
        Join(Flashbacks, nameof(Choices.Flashbacks), c => Number(c.Flashbacks), (c, value) => c with { Flashbacks = Number(value) });
        Join(Abs, nameof(Choices.Abs), c => c.Abs, (c, value) => c with { Abs = value });
        Join(TractionControl, nameof(Choices.TractionControl), c => c.TractionControl, (c, value) => c with { TractionControl = value });
        Join(StabilityControl, nameof(Choices.StabilityControl), c => c.StabilityControl, (c, value) => c with { StabilityControl = value });
        Join(CorneringAssist, nameof(Choices.CorneringAssist), c => c.CorneringAssist, (c, value) => c with { CorneringAssist = value });
        Join(SteeringAssist, nameof(Choices.SteeringAssist), c => c.SteeringAssist, (c, value) => c with { SteeringAssist = value });
    }

    public override string Title => "Session";
    public override string Top => "Session";
    public override IReadOnlyList<Section> Sections => [DifficultySection, BeforeSection];
    public override string Lead => lead;

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static int Number(string id) => int.Parse(id, NumberStyles.None, CultureInfo.InvariantCulture);

    public override void ShowState(LauncherActions can, Choices choices)
    {
        base.ShowState(can, choices);
        lead = can.SessionSummary;
        LauncherDifficulty.Content = choices.LauncherDifficulty ? "On. Practice and Race start with the choices below." : "Off. The game's own difficulty is used.";
        DifficultyEditors.IsEnabled = choices.LauncherDifficulty;
    }
}
