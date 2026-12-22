namespace GRIDAutosportVR.Wpf;

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

// A page of settings. The window asks every page for its values, starting from the choices it last
// showed, so a setting without an editor here keeps its value.
internal interface ISettingsPage
{
    string Title { get; }
    FrameworkElement Body { get; }
    IReadOnlyList<Section> Sections { get; }
    event Action? Edited;                 // By the player, not by Show.
    void Show(Choices choices);
    Choices Apply(Choices choices);
    void ShowCatalog(ContentCatalog catalog);
    void ShowState(LauncherActions can, Choices choices); // What can be edited now, and the page's lead text.
    string Lead { get; }
}

// What the next launch starts: the game's menus, or a car, track and event of your own.
internal sealed partial class SessionPage : UserControl, ISettingsPage
{
    private ContentCatalog catalog = ContentCatalog.Empty;
    // A car or track that is not installed (or before the catalog loads) stays chosen until replaced,
    // and Night stays chosen while a route without a night version shows Day.
    private string chosenCar = "", chosenTrack = "", chosenTime = "day";
    private bool showing;

    public SessionPage()
    {
        InitializeComponent();
        LaunchMode.Fill([("Normal", "Normal"), ("Practice", "Practice"), ("Race", "Race")]);
        TimeOfDay.Fill([("day", "Day"), ("night", "Night")]);
        OpponentCars.Fill([("same", "Same car"), ("class", "Same discipline"), ("mixed", "Mixed")]);
        Laps.Maximum = RaceSession.MaxLaps; Opponents.Maximum = RaceSession.MaxOpponents;
        Transmission.Fill(Difficulty.Transmissions);
        AiDifficulty.Fill(Difficulty.AiLevels.Select((label, level) => (Number(level), label)));
        Damage.Fill([("full", "Full"), ("visual", "Visual only")]);
        Flashbacks.Fill(Enumerable.Range(0, Difficulty.MaxFlashbacks + 1).Select(count => (Number(count), Difficulty.FlashbackLabel(count))));

        DifficultyNote.Note = SettingHelp.DifficultyNotes; TransmissionNote.Note = SettingHelp.TransmissionNotes;
        BeforeVrNote.Note = SettingHelp.BeforeVrNotes; LaunchVrNote.Note = SettingHelp.LaunchVrNotes; BeforeLaunchNote.Note = SettingHelp.BeforeLaunchNotes;
        foreach (var (editor, setting) in new (FrameworkElement, string)[]
        {
            (LaunchMode, nameof(Choices.LaunchMode)), (SessionCar, nameof(Choices.Car)), (SessionTrack, nameof(Choices.Track)), (TimeOfDay, nameof(Choices.TimeOfDay)),
            (Laps, nameof(Choices.Laps)), (Opponents, nameof(Choices.Opponents)), (OpponentCars, nameof(Choices.OpponentCars)), (VrCockpit, nameof(Choices.VrCockpit)),
            (LauncherDifficulty, nameof(Choices.LauncherDifficulty)), (Transmission, nameof(Choices.Transmission)), (AiDifficulty, nameof(Choices.AiDifficulty)), (Flashbacks, nameof(Choices.Flashbacks)),
        }) editor.ToolTip = SettingHelp.For(setting);

        SessionCar.SelectionChanged += (_, _) => { if (!showing && SessionCar.SelectedItem is CarItem car) chosenCar = car.Id; };
        SessionTrack.SelectionChanged += (_, _) => { if (!showing && SessionTrack.SelectedItem is TrackItem track) { chosenTrack = track.Id; ShowTime(); } };
        TimeOfDay.SelectionChanged += (_, _) => { if (!showing && catalog.HasNight(chosenTrack)) chosenTime = TimeOfDay.Id(); };
        foreach (var list in new Selector[] { LaunchMode, SessionCar, SessionTrack, TimeOfDay, OpponentCars, Transmission, AiDifficulty, Damage, Flashbacks })
            list.SelectionChanged += (_, _) => Edit();
        foreach (var number in new[] { Laps, Opponents }) number.ValueChanged += Edit;
        LauncherDifficulty.Checked += (_, _) => ShowDifficultyState(); LauncherDifficulty.Unchecked += (_, _) => ShowDifficultyState();
        // Not Click: a screen reader's toggle does not raise it.
        foreach (var tick in new[] { VrCockpit, LauncherDifficulty, Abs, TractionControl, StabilityControl, CorneringAssist, SteeringAssist })
        {
            tick.Checked += (_, _) => Edit(); tick.Unchecked += (_, _) => Edit();
        }
        Show(new());
    }

    public string Title => "Session";
    public FrameworkElement Body => this;
    public IReadOnlyList<Section> Sections => [DifficultySection, BeforeSection];
    public string Lead { get; private set; } = "";
    public event Action? Edited;

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static int Number(Selector list, int otherwise) => int.TryParse(list.Id(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : otherwise;

    private void Edit() { if (!showing) Edited?.Invoke(); }

    public void Show(Choices choices)
    {
        showing = true;
        try
        {
            LaunchMode.Pick(choices.LaunchMode); OpponentCars.Pick(choices.OpponentCars);
            Laps.Value = choices.Laps; Opponents.Value = choices.Opponents; VrCockpit.IsChecked = choices.VrCockpit;
            (chosenCar, chosenTrack, chosenTime) = (choices.Car, choices.Track, choices.TimeOfDay);
            ShowEvent();
            LauncherDifficulty.IsChecked = choices.LauncherDifficulty;
            Transmission.Pick(choices.Transmission); AiDifficulty.Pick(Number(choices.AiDifficulty));
            Damage.Pick(choices.FullDamage ? "full" : "visual"); Flashbacks.Pick(Number(choices.Flashbacks));
            Abs.IsChecked = choices.Abs; TractionControl.IsChecked = choices.TractionControl; StabilityControl.IsChecked = choices.StabilityControl;
            CorneringAssist.IsChecked = choices.CorneringAssist; SteeringAssist.IsChecked = choices.SteeringAssist;
            ShowDifficultyState();
        }
        finally { showing = false; }
    }

    public Choices Apply(Choices choices) => choices with
    {
        LaunchMode = LaunchMode.Id(), Car = chosenCar, Track = chosenTrack, TimeOfDay = chosenTime,
        Laps = Laps.Value, Opponents = Opponents.Value, OpponentCars = OpponentCars.Id(), VrCockpit = VrCockpit.IsChecked == true,
        LauncherDifficulty = LauncherDifficulty.IsChecked == true, Transmission = Transmission.Id(),
        AiDifficulty = Number(AiDifficulty, choices.AiDifficulty), FullDamage = Damage.Id() != "visual", Flashbacks = Number(Flashbacks, choices.Flashbacks),
        Abs = Abs.IsChecked == true, TractionControl = TractionControl.IsChecked == true, StabilityControl = StabilityControl.IsChecked == true,
        CorneringAssist = CorneringAssist.IsChecked == true, SteeringAssist = SteeringAssist.IsChecked == true,
    };

    public void ShowCatalog(ContentCatalog value)
    {
        showing = true;
        try
        {
            catalog = value;
            SessionCar.ItemsSource = value.Cars; SessionTrack.ItemsSource = value.Tracks;
            ShowEvent();
        }
        finally { showing = false; }
    }

    private void ShowEvent()
    {
        SessionCar.SelectedItem = catalog.Cars.FirstOrDefault(car => car.Id == chosenCar);
        SessionTrack.SelectedItem = catalog.Tracks.FirstOrDefault(track => track.Id == chosenTrack);
        ShowTime();
    }

    private void ShowTime()
    {
        var was = showing; showing = true;
        try { TimeOfDay.Pick(chosenTime == "night" && catalog.HasNight(chosenTrack) ? "night" : "day"); }
        finally { showing = was; }
    }

    private void ShowDifficultyState()
    {
        var on = LauncherDifficulty.IsChecked == true;
        LauncherDifficulty.Content = on ? "On. Practice and Race start with the choices below." : "Off. The game's own difficulty is used.";
        DifficultyEditors.IsEnabled = on;
    }

    public void ShowState(LauncherActions can, Choices choices)
    {
        Lead = can.SessionSummary;
        LaunchModeNote.Lead = SettingHelp.LaunchMode(choices.LaunchMode);
        LaunchModeNote.Note = SettingHelp.SessionNotes;
        LaunchModeRow.IsEnabled = can.Idle;
        CarRow.IsEnabled = TrackRow.IsEnabled = LapsRow.IsEnabled = can.Event;
        TimeRow.IsEnabled = can.TimeOfDay;
        NoNight.Visibility = can.Event && !can.TimeOfDay && SessionTrack.SelectedItem is not null ? Visibility.Visible : Visibility.Collapsed;
        OpponentsRow.IsEnabled = OpponentCarsRow.IsEnabled = can.Opponents;
        CameraRow.IsEnabled = can.Camera;
    }
}
