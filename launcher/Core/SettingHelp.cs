namespace GRIDAutosportVR;

// The tooltip of a setting, by its name in Choices, and the notes beside settings: the same words in
// every launcher window.
internal static class SettingHelp
{
    private static readonly Dictionary<string, string> Texts = new()
    {
        [nameof(Choices.LaunchMode)] = "Normal opens the game's menus. Practice starts the selected car and track on your own. Race adds computer-controlled opponents. Practice and Race apply to Launch VR and Launch.",
        [nameof(Choices.Car)] = "Your car for Practice or Race. The discipline after the name groups Same discipline opponents.",
        [nameof(Choices.Track)] = "The circuit or street route for Practice or Race.",
        [nameof(Choices.TimeOfDay)] = "Practice and Race by day or at night. The game has night versions of most routes at Algarve, Austin, Brands Hatch, Hockenheim, Mont-Tremblant, Okutama, Sepang, Spa-Francorchamps and Yas Marina; other routes run by day.",
        [nameof(Choices.Laps)] = $"Laps for Practice or Race, 1–{RaceSession.MaxLaps}.",
        [nameof(Choices.Opponents)] = $"Race only: 1–{RaceSession.MaxOpponents} computer-controlled opponents. You start on pole.",
        [nameof(Choices.OpponentCars)] = "Race only. Same car uses your car in its other liveries. Same discipline picks other installed cars of your car's discipline. Mixed picks any installed cars.",
        [nameof(Choices.VrCockpit)] = "Practice and Race in VR start in the driver's seat (the game's head camera) instead of the chase camera. The game's change-camera button still switches views. Normal races keep the camera you last used.",
        [nameof(Choices.LauncherDifficulty)] = "Off (default): Practice and Race use the game's default difficulty. On: they start with the choices below. Normal launches keep your save profile's difficulty.",
        [nameof(Choices.Transmission)] = "The transmission for Practice and Race. H-pattern needs a shifter bound in Controls → Driving; with clutch needs Clutch bound.",
        [nameof(Choices.AiDifficulty)] = "How fast the computer-controlled opponents are in Race.",
        [nameof(Choices.Flashbacks)] = "How many flashbacks you have in each session.",
    };

    // Null for a setting whose own page explains it.
    public static string? For(string setting) => Texts.GetValueOrDefault(setting);

    internal const string
        SessionNotes = "Normal opens the game's own menus, where you choose cars and events. Practice starts the selected car and track on your own; Race adds 1–11 computer-controlled opponents. Practice and Race apply to Launch VR and to Launch on the desktop. Pause with the game's pause button (Esc, or Start on a controller) to restart or quit; Quit closes the game, and the launcher restores the original files.",
        LaunchVrNotes = "Launch VR starts GRID Autosport with the VR renderer. The startup videos, loading screens and menus appear on a screen in front of your seat. Races are in stereo with head tracking. Choose Quit in the game to let the launcher restore the original files. After an interrupted session, choose Restore original files.",
        BeforeVrNotes = "Connect your headset to its 32-bit OpenXR runtime, for example Virtual Desktop, before Launch VR. The launcher checks the runtime first and stops if no headset answers.",
        BeforeLaunchNotes = "Launch starts the game on the desktop. With Normal it is the unmodified game; with Practice or Race the launcher adds the session's files, as for VR, and restores the original files when the game exits.",
        DifficultyNotes = "Practice and Race start without your save profile, so they use the game's default difficulty: Medium AI, automatic transmission, ABS and traction control on, full damage and 5 flashbacks. Turn this on to start them with your own choices instead. The game's Difficulty screen in the pause menu shows these choices during the session, and a change made there applies when the game restarts the event for it. Normal launches keep the difficulty from your save profile.",
        TransmissionNotes = "A manual H-pattern transmission needs a shifter bound to Gear 1–7 and Reverse in Controls → Driving; a transmission with clutch needs Clutch bound.";

    // What one launch mode does, in a sentence.
    public static string LaunchMode(string mode) => mode switch
    {
        "Practice" => "Starts the selected car and track on your own.",
        "Race" => "Starts the selected car and track with computer-controlled opponents.",
        _ => "Opens the game's own menus, where you choose cars and events.",
    };

    // A note's first sentence and the rest of it.
    public static (string First, string More) Split(string note)
    {
        var end = note.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? (note, "") : (note[..(end + 1)], note[(end + 2)..]);
    }
}
