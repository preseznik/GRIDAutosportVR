namespace GRIDAutosportVR.Wpf;

using System.Windows.Controls;

// What the next launch starts: the game's menus, or a car, track and event of your own.
internal sealed partial class EventEditors : SettingsPart
{
    private ContentCatalog catalog = ContentCatalog.Empty;
    // A car or track that is not installed (or before the catalog loads) stays chosen until replaced,
    // and Night stays chosen while a route without a night version shows Day.
    private string chosenCar = "", chosenTrack = "", chosenTime = "day";

    public EventEditors()
    {
        InitializeComponent();
        LaunchMode.Fill([("Normal", "Normal"), ("Practice", "Practice"), ("Race", "Race")]);
        TimeOfDay.Fill([("day", "Day"), ("night", "Night")]);
        OpponentCars.Fill([("same", "Same car"), ("class", "Same discipline"), ("mixed", "Mixed")]);
        Laps.Range(1, RaceSession.MaxLaps); Opponents.Range(1, RaceSession.MaxOpponents);

        Join(LaunchMode, nameof(Choices.LaunchMode), c => c.LaunchMode, (c, value) => c with { LaunchMode = value });
        Join(Laps, nameof(Choices.Laps), c => c.Laps, (c, value) => c with { Laps = (int)value });
        Join(Opponents, nameof(Choices.Opponents), c => c.Opponents, (c, value) => c with { Opponents = (int)value });
        Join(OpponentCars, nameof(Choices.OpponentCars), c => c.OpponentCars, (c, value) => c with { OpponentCars = value });
        Join(VrCockpit, nameof(Choices.VrCockpit), c => c.VrCockpit, (c, value) => c with { VrCockpit = value });

        Join(c => { (chosenCar, chosenTrack, chosenTime) = (c.Car, c.Track, c.TimeOfDay); ShowEvent(); }, c => c with { Car = chosenCar, Track = chosenTrack, TimeOfDay = chosenTime });
        SessionCar.ToolTip = SettingHelp.For(nameof(Choices.Car)); SessionTrack.ToolTip = SettingHelp.For(nameof(Choices.Track)); TimeOfDay.ToolTip = SettingHelp.For(nameof(Choices.TimeOfDay));
        SessionCar.SelectionChanged += (_, _) => { if (Showing || SessionCar.SelectedItem is not CarItem car) return; chosenCar = car.Id; Edit(); };
        SessionTrack.SelectionChanged += (_, _) => { if (Showing || SessionTrack.SelectedItem is not TrackItem track) return; chosenTrack = track.Id; Fill(ShowTime); Edit(); };
        TimeOfDay.SelectionChanged += (_, _) => { if (Showing) return; if (catalog.HasNight(chosenTrack)) chosenTime = TimeOfDay.Id(); Edit(); };
    }

    public string Notes { get; set; } = SettingHelp.SessionNotes;
    public bool OnlyUseful { get; set; } // The Simple view leaves out what the launch mode does not use.

    public override void ShowCatalog(ContentCatalog value) => Fill(() =>
    {
        catalog = value;
        SessionCar.ItemsSource = value.Cars; SessionTrack.ItemsSource = value.Tracks;
        ShowEvent();
    });

    private void ShowEvent()
    {
        SessionCar.SelectedItem = catalog.Cars.FirstOrDefault(car => car.Id == chosenCar);
        SessionTrack.SelectedItem = catalog.Tracks.FirstOrDefault(track => track.Id == chosenTrack);
        ShowTime();
    }

    private void ShowTime() => TimeOfDay.Pick(chosenTime == "night" && catalog.HasNight(chosenTrack) ? "night" : "day");

    public override void ShowState(LauncherActions can, Choices choices)
    {
        LaunchModeNote.Lead = SettingHelp.LaunchMode(choices.LaunchMode);
        LaunchModeNote.Note = Notes;
        LaunchModeRow.IsEnabled = can.Idle;
        CarRow.IsEnabled = TrackRow.IsEnabled = LapsRow.IsEnabled = can.Event;
        TimeRow.IsEnabled = can.TimeOfDay;
        NoNight.Visibility = Shown(can.Event && !can.TimeOfDay && SessionTrack.SelectedItem is not null);
        OpponentsRow.IsEnabled = OpponentCarsRow.IsEnabled = can.Opponents;
        CameraRow.IsEnabled = can.Camera;
        if (!OnlyUseful) return;
        foreach (var row in new[] { CarRow, TrackRow, TimeRow, LapsRow, CameraRow }) row.Visibility = Shown(choices.LaunchMode != "Normal");
        foreach (var row in new[] { OpponentsRow, OpponentCarsRow }) row.Visibility = Shown(choices.LaunchMode == "Race");
    }
}
