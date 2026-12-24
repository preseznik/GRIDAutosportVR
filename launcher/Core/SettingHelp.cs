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
        [nameof(Choices.RecenterKey)] = "Click, then press the key (with Ctrl, Alt or Shift) that recenters your view in VR.",
        [nameof(Choices.FlatKey)] = "Click, then press the key (with Ctrl, Alt or Shift) that switches the race between VR and the flat screen; Backspace for no key.",
        [nameof(Choices.FlatDevice)] = "Bind a controller or wheel button that switches the race between VR and the flat screen.",
        [nameof(Choices.HudShow)] = "Show the race HUD in VR, even if the game's HUD options or difficulty settings turn it off. Off hides it. Applies to the next VR launch.",
        [nameof(Choices.HudDial)] = "The rev dial with speed and gear.",
        [nameof(Choices.HudMinimap)] = "The track map.",
        [nameof(Choices.HudCounters)] = "The lap and time counters.",
        [nameof(Choices.HudPositions)] = "Your race position and the gaps to the cars around you.",
        [nameof(Choices.ForceFeedbackOverride)] = ForceFeedbackNotes,
        [nameof(Choices.CockpitWheel)] = CockpitWheelNotes,
        [nameof(Choices.RemoveSteeringCorrections)] = SteeringCorrectionNotes,
        [nameof(Choices.RumbleStrength)] = RumbleNotes,
        [nameof(Choices.EngineRumble)] = RumbleEffectNotes,
        [nameof(Choices.BrakeRumble)] = RumbleEffectNotes,
        [nameof(Choices.WheelRotation)] = "Your wheel's rotation lock to lock, as set in its driver software (900° is common). Used by Hide driver and Follow.",
        [nameof(Choices.TextureFiltering)] = "How sharply the game's textures are filtered in VR. 16x anisotropic (default) keeps walls and the road sharp at steep angles; Steadier distance trades a little distant sharpness for less flicker in fine detail; Game keeps the game's own, mostly 4x.",
        [nameof(Choices.CockpitLight)] = "Always (default): the inside of the car keeps a faint light in night races and its detail in shade and tunnels in day races, instead of turning pure black. At night: only in night races. Off: the game's own cockpit.",
        [nameof(Choices.VrFieldOfView)] = "Lower values trim the edges of your VR view and render a proportionally smaller picture, which saves GPU time. 100% (default) keeps the headset's full view; objects keep their normal size. Below the suggested 50% the view gets very narrow. Applies to the next VR launch.",
        [nameof(Choices.VrFieldOfViewCrop)] = "All edges trims the view evenly. Top and bottom keeps the full width, like looking out of a helmet visor. Applies when Field of view is below 100%.",
        [nameof(Choices.ClassicColor)] = "On: the lighter, lower-contrast colors of version 0.2.0 and earlier. Off (default): the headset matches the game on a monitor.",
        [nameof(Choices.DiagnosticLogging)] = "On: the next VR launch saves extra troubleshooting detail in its session logs (a line a second while driving). Leave off for normal play.",
        [nameof(Choices.PerformanceDisplay)] = "On: the next VR launch shows FPS (frames sent to the headset each second, against its refresh rate) and GPU usage (the graphics card's busiest engine, other applications included) in a small panel below your view. N/A means unavailable.",
        [nameof(Choices.SkipIntro)] = "On: the game's two startup logo videos are skipped when it starts in VR. Applies to the next VR launch.",
        [nameof(Choices.Intro3D)] = "On: the camera shots before a race starts are shown in 3D around you, without the game's 2D info panel and wipes. Off: they play on the screen ahead of you. Finish cameras and results always use the screen. Applies to the next VR launch.",
        [nameof(Choices.ScreenDistance)] = "How far ahead of your seat the screen for videos, loading and menus appears, 1.5–6 m in 0.5 m steps. Default: 1.5 m. Applies to the next VR launch.",
        [nameof(Choices.HudDistance)] = "How far ahead of your seat the HUD appears, 0.15–20 m in 0.05 m steps. Its apparent size stays the same. Default: 1 m. Applies to the next VR launch.",
        [nameof(Choices.HudSize)] = "The HUD's apparent size, 10–200% in 5% steps. Default: 100%. Applies to the next VR launch.",
        [nameof(Choices.HudUp)] = "Moves the HUD up or down from straight ahead, −100 to +60 cm. Default: 0. Applies to the next VR launch.",
        [nameof(Choices.HudRight)] = "Moves the HUD left or right, −100 to +100 cm. Default: 0. Applies to the next VR launch.",
        [nameof(Choices.GraphicsQuality)] = "Quality presets mirror the game's own Graphics menu presets. VR Balanced is High with Medium crowd and VR anti-aliasing Off; Potato is Ultra Low with anti-aliasing Off and 70% render scale.",
        [nameof(Choices.VrMsaa)] = "Multisample anti-aliasing for the VR eyes. Each step costs GPU time at headset resolution; Off with a higher render scale often looks sharper for the same cost. Game setting keeps the game's own choice.",
        [nameof(Choices.DesktopVSync)] = "Desktop Launch only. On (default) syncs frames to the monitor's refresh rate. Launch VR always turns VSync off so the headset sets the frame rate.",
        [nameof(Choices.DesktopMsaa)] = "Multisample anti-aliasing for desktop Launch. Game setting keeps the game's own choice.",
        [nameof(Choices.DesktopDisplay)] = "Fullscreen or a window for desktop Launch, at the resolution the game has. Game setting keeps the game's own choice.",
    };

    // Before the Simple view's player sees every option for the first time.
    public const string AdvancedTitle = "Switch to Advanced view", AdvancedQuestion = "This shows every launcher option.\nYour settings stay unchanged.";

    // Before the launcher changes to its other window with choices that are not saved.
    public const string UnsavedTitle = "Unsaved changes", UnsavedQuestion = "Save your changes before the launcher switches?\nIf you discard them, your last saved settings stay.";

    // Null for a setting whose own page explains it.
    public static string? For(string setting) => Texts.GetValueOrDefault(setting);

    internal const string
        SessionNotes = "Normal opens the game's own menus, where you choose cars and events. Practice starts the selected car and track on your own; Race adds 1–11 computer-controlled opponents. Practice and Race apply to Launch VR and to Launch on the desktop. Pause with the game's pause button (Esc, or Start on a controller) to restart or quit; Quit closes the game, and the launcher restores the original files.",
        LaunchVrNotes = "Launch VR starts GRID Autosport with the VR renderer. The startup videos, loading screens and menus appear on a screen in front of your seat. Races are in stereo with head tracking. Choose Quit in the game to let the launcher restore the original files. After an interrupted session, choose Restore original files.",
        BeforeVrNotes = "Connect your headset to its 32-bit OpenXR runtime, for example Virtual Desktop, before Launch VR. The launcher checks the runtime first and stops if no headset answers.",
        BeforeLaunchNotes = "Launch starts the game on the desktop. With Normal it is the unmodified game; with Practice or Race the launcher adds the session's files, as for VR, and restores the original files when the game exits.",
        DifficultyNotes = "Practice and Race start without your save profile, so they use the game's default difficulty: Medium AI, automatic transmission, ABS and traction control on, full damage and 5 flashbacks. Turn this on to start them with your own choices instead. The game's Difficulty screen in the pause menu shows these choices during the session, and a change made there applies when the game restarts the event for it. Normal launches keep the difficulty from your save profile.",
        TransmissionNotes = "A manual H-pattern transmission needs a shifter bound to Gear 1–7 and Reverse in Controls → Driving; a transmission with clutch needs Clutch bound.",
        HudFollowNotes = "Follow view off keeps the race HUD in place ahead of your seated position. On moves it with your head, as the game's own HUD does. Loading screens stay in place in both modes. Applies to the next VR launch.",
        FieldOfViewNotes = "Field of view trims the edges of your view while you drive and renders a proportionally smaller picture, for more performance: at 70% the game draws about half the pixels. Objects keep their normal size, and the trimmed edges stay black. All edges trims the view evenly; Top and bottom (helmet) keeps the full width, like looking out of a helmet visor. Menus, loading screens and videos keep their full screen, a little less sharp at low values. The HUD keeps its place: if its edges fall in the trimmed area, make it smaller under VR HUD → Size. Applies to the next VR launch.",
        HudPartsNotes = "Show HUD and the HUD parts replace the game's own HUD options (Options → HUD Options) in VR sessions; your game settings stay as they are.",
        HudPlacementNotes = "With Follow view off, Distance sets how far ahead of your seat the HUD appears (it keeps the same apparent size), Size makes it smaller or larger, and Height and Sideways move it. Close and small, just in front of the dashboard or wheel, it looks like part of the cockpit; placed behind the dashboard it would float through it. The HUD moves as a whole, and one placement is used for every car. In the cockpit, Tab then H (Xbox controller: left stick click, then X) adjusts it live: Up / Down height, Left / Right distance, Shift with Left / Right sideways, + / − size, Enter saves; Controls → Seat → Panel controls sets the keys and buttons.",
        RumbleNotes = "Controller rumble sets how strongly an Xbox controller rumbles. The game's own rumble is weak: you mostly feel hard hits, hardly kerbs, gravel or scrapes. Above 100% weak rumble is about that many times stronger and strong rumble rises towards full, so crashes still stand out. 100% is the game's own; the game's Vibration setting still applies. 300% by default. Launch VR, and Practice / Race on the desktop.",
        RumbleEffectNotes = "The game has no rumble for the engine while you drive, or for braking. Engine adds a hum that rises with the revs, and a pulse on the rev limiter; Braking adds rumble as you brake at speed, and a fast pulse when a wheel locks or ABS works. 0% turns either off. Only a controller you drive with gets them. They come from the game's motion telemetry, which the launcher keeps on this PC for the session; your own UDP telemetry (SimHub and the like, extradata 3) is read and still sent. With D-BOX's software installed the game's D-BOX motion output is kept, and there is no engine or braking rumble. Launch VR, and Practice / Race on the desktop.",
        SteeringCorrectionNotes = "As the car moves, the game adds its own corrections to the cockpit wheel's animation, up to half its lock either way, so the wheel and the driver's hands shake. When on, the wheel follows your steering alone, still smoothed as the game smooths it (on by default). Handling and force feedback are unchanged. Works with every Cockpit wheel choice. VR launches only.",
        CockpitWheelNotes = "The game turns the steering wheel in the cockpit about 90° each way at full lock, whatever your wheel's rotation. Set Your wheel's rotation to the rotation in your wheel's driver software (G HUB, Fanatec, Thrustmaster), lock to lock. Hide driver hides the driver in the cockpit view and turns the wheel as far as your own. Follow keeps the driver: the wheel turns with yours, degree for degree, up to the game's full lock, and stays there as you turn further. VR launches only.",
        ForceFeedbackNotes = "When on, the VR renderer adjusts the force GRID Autosport sends to your wheel. Wheel weight scales the steady steering force, Vibration the kerbs, road surface and impacts, and Strength both. 100% is the game's force unchanged. The game's own force feedback settings still apply and are not changed. Applies to the next Launch VR; the desktop Launch is the unmodified game.",
        RenderScaleNotes = "100% renders each eye at the connected headset's recommended resolution. Lower values trade detail for performance; higher values sharpen the image and use more GPU time and memory. Headset output stays at 100%. The launcher reads the headset's resolution before every VR launch.",
        TextureFilteringNotes = "The game filters most surfaces at only 4x anisotropic, which blurs building walls, barriers and the road at steep angles. 16x anisotropic keeps them sharp. Steadier distance also softens distant textures slightly, so fine detail flickers less. Applies to the next VR launch.",
        ClassicColorNotes = "The headset shows the game's colors as a monitor does. Classic colors keeps the lighter, lower-contrast look of version 0.2.0 and earlier. Applies to the next VR launch.",
        CockpitLightNotes = "The game draws the parts of the car's interior that get little light pure black: at night nearly the whole cockpit, by day the parts in shade. Always (default) keeps the dashboard, steering wheel, your arms and the seats visible: in night races faintly, lit by the night around you and a little more, and in day races in shade and tunnels, while sunlit parts look as before. At night does this only in night races. Off keeps the game's own cockpit. Applies to the next VR launch.",
        ScreenNotes = "Startup videos, loading screens, menus and the pause menu appear on a 16:9 screen fixed in front of your seat, up to 2.4 m wide; further back makes it smaller in view, and it stays in place until you recenter. The pre-race intro shots use it too, unless Intro shots is on: then they are shown in 3D, without the game's 2D info panel. Finish cameras and results always use the screen. Applies to the next VR launch.",
        ShortcutNotes = "Click a key above to change it before launching, then press the new key with any Ctrl, Alt or Shift; Backspace leaves Flat screen without a key. Press Escape to cancel. Save settings or launch to keep it; it applies to the next VR session. The game's own F11 recenter keeps working.",
        DeviceButtonNotes = "A button or hat direction on an Xbox controller or a wheel that recenters, or switches the flat screen, as its key does, alongside it. The launcher watches them while the game runs.",
        AlignmentNotes = "Reset your position and forward direction without changing the horizon. Untick to align pitch and roll to your current head pose too. Applies on the next VR launch.",
        DrivingNotes = "Driving controls… opens the bindings: the binding wizard, one action at a time with Key… or Device…, calibration (deadzone, saturation, direction), the Xbox preset and saved profiles. Live input… shows every connected controller, wheel and pedal set as you move it, with a rumble / force feedback test.",
        SeatNotes = "Moves your head from the game's own cockpit position for the chosen car, up to 50 cm each way. It applies in the cockpit view only, in VR. Changes here are saved at once and apply to the next VR launch.",
        GameFolderNotes = "The unmodified Steam version starts through Steam in its registered folder and directly elsewhere. The 2014 GRIDAutosport.exe 1.0.103.1840 and recognized modified copies start directly in any folder. Modified copies are untested.",
        RuntimeNotes = "OpenXR (system Default) uses this PC's 32-bit OpenXR runtime. VDXR connects through Virtual Desktop (keep SteamVR closed); SteamVR connects through SteamVR. The choice applies to the headset check and the next VR launch only; the system default is unchanged.",
        SkipIntroNotes = "Skips the two startup logo videos when the game starts in VR. Practice and Race have none; the career's discipline videos and the pre-race intro shots still play. Applies to the next VR launch.",
        DiagnosticsNotes = "Diagnostic logging records frame rate and GPU usage each second, plus your graphics card, Windows version and OpenXR runtime. The performance display shows live readings below your view in VR. Both apply to the next VR launch.",
        HeadsetCheckNotes = "Check the 32-bit OpenXR runtime, or show a marker in each eye for up to 20 seconds. Connect your headset first.",
        VrCompatibilityNotes = "If an OpenXR add-on such as ReShade or OBS Mirror stops VR from starting, Launch VR names it and offers to disable it for GRID Autosport VR only. Other applications keep their settings.",
        RestoreDefaultsNotes = "Reset launcher choices. Save settings or launch to keep the reset. Game files and settings are unchanged.",
        UseClassicNotes = "The launcher opens again in its previous window, now and at every start. Settings, careers and driving controls stay the same. Its Settings → Launcher preferences brings this window back.",
        UseNewNotes = "The launcher opens again in its new window, now and at every start. Settings, careers and driving controls stay the same. Its Settings → Launcher preferences brings this window back.",
        NewLauncherNotes = "Your settings, careers and driving controls are the same as before. The previous window is still here as the Classic launcher: Settings → Launcher preferences (in the Advanced view) switches to it at any time.",
        RedStyleNotes = "The Classic launcher's red accents, or off for the plain Windows look. Both follow Windows light/dark and high-contrast settings. Save settings or launch to keep your choice.",
        NoProbeNotes = "Place AutosportXRProbe.exe in this package's probe folder to enable these checks.",
        GraphicsPresetNotes = "Game settings uses the quality you chose in GRID Autosport. Any other preset applies to VR launches only: the launcher sets it in the game's graphics settings for the session and puts yours back afterwards. Changes made inside the game during a VR session last for that session only.",
        QualityNotes = "The game's own Graphics menu settings. With Game settings selected they show your current choices; changing one switches to Custom. Resolution, window and VSync stay as the game has them.",
        DesktopNotes = "For Launch on the desktop, Normal and Practice / Race. VSync On (default) holds the frame rate to your monitor's refresh rate, without tearing. The launcher sets these in the game's own graphics settings just before the desktop Launch, so they stay as if chosen in the game's menu. Launch VR always runs without VSync, so the headset sets the frame rate, and puts your settings back afterwards.",
        PanelNotes = "In the cockpit, the open key or button (Tab, or the left stick click on an Xbox controller) opens the seat panel; the Seat / HUD page key or button (H, X) switches to placing the HUD (with Follow view off). Up and down move the seat or HUD up and down, back and forward move the seat back and forward or the HUD closer and further, sideways moves it left and right (on the keyboard also Shift with back and forward), and smaller / larger size the HUD; held, they repeat. Save and close keeps both, Cancel undoes, Reset clears the page shown. Keyboard, controller and wheel all work at once. While the panel is open the game sees neither its keys nor the Xbox controller; wheel buttons still reach the game, so bind ones the game does not use. Click a keyboard key, then press the new key (Backspace: none, for the optional ones; Escape cancels). Wheel D-pad to move binds the D-pad of a connected wheel to up, down, back and forward. Save settings or launch to keep changes.",
        CareerNotes = "Each profile is a separate GRID Autosport career with its own saves; graphics settings and launcher controls are shared. The selected profile is used by Launch VR and by Launch on the desktop, which then starts through the launcher too. Your current Steam career stays as it is and is used again when you choose Current game career.",
        FreshCareerNotes = "A fresh career starts at the game's Load Saved Data screen with no save: choose Start new game. Profiles stay on this PC; they do not sync to Steam Cloud. Close GRID Autosport before switching, creating or deleting profiles.",
        QuickPlayNotes = "Normal opens the game's own menus. Practice starts the chosen car and track on your own; Race adds computer-controlled opponents. Connect your headset to its 32-bit OpenXR runtime, then Launch VR.",
        QuickPerformanceNotes = "Recommend for this PC suggests a preset and VR render scale from your last VR session, or from your graphics card and headset. Game settings keeps the quality you chose in GRID Autosport. Save or launch to keep your choices.",
        SimpleViewNotes = "Advanced shows every graphics, VR, controls and runtime option. Switching views keeps every choice, including ones Simple does not show.",
        RecommendTip = "Suggest a preset and VR render scale. Uses your last measured VR session when it used the same quality and anti-aliasing as now; otherwise estimates from this PC's graphics card and the headset resolution. Nothing is saved until you Save or launch; Undo preset restores your previous choices.",
        LastSessionTip = "Measured by the VR renderer while the race is in stereo: frame rate in one-second windows against the headset's display rate. Menus, the seated screen, pauses and loading are excluded.",
        RefreshHeadsetTip = "Read the connected headset's recommended resolution through the 32-bit OpenXR runtime.",
        RestoreFilesTip = "Remove the VR files left by an interrupted session and restore the original game executable.",
        ViewTip = "Simple shows the essential setup on one page. Advanced shows every option. Switching views never changes or saves a setting.",
        IntelTip = "Requires Intel-specific graphics extensions, so it stays Off.";

    // The numbers in these come from the code.
    internal static string CockpitTextureNotes(CockpitPackCatalog pack) => $"Sharper, AI-redrawn cockpit artwork for {pack.Cars} cars at 2048 x 2048 (the originals are 512 x 512). It is an optional {pack.SizeLabel} download from this project's GitHub releases, made the first time you launch VR with it on (or Download now); Install from file… takes a copy of {pack.Asset} instead. Markings and materials can differ slightly from the originals. Game files are not changed: the VR renderer swaps the textures in memory, and untick to use the originals again. Applies to the next VR launch.";
    internal static string LogHistoryNotes => $"Open logs shows the latest session. Log history shows all retained sessions. The launcher keeps the newest {DataCleanup.KeepNewest} sessions and everything from the last {DataCleanup.KeepDays} days. It deletes older sessions only after verifying recovery.";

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
