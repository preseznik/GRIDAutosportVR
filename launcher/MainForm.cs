using System.Diagnostics;

namespace GRIDAutosportVR;

// GRID2VR's launcher layout (header, status, tabs of collapsible sections, notice, footer) with
// the Autosport actions: Steam game folder, normal VR play through the bridge, runtime checks.
internal sealed partial class MainForm : LauncherForm
{
    private const string HudHelp = "Follow view off keeps the race HUD in place ahead of your seated position. On moves it with your head, as the game's own HUD does. Loading screens stay in place in both modes. Applies to the next VR launch.";
    private string? gameFolder;
    private readonly string? probePath, rendererPath;
    private readonly SelectableStatusText state = new() { Name = "SessionStatus", AccessibleName = "Session status" },
        notice = new() { Name = "SessionNotice", AccessibleName = "Session message" };
    private readonly TextBox gamePath = new() { Name = "GameFolder", ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Steam game folder" };
    private readonly Button browse = Button("Choose game folder…", "BrowseGame"), query = Button("Check runtime", "CheckRuntime"),
        pattern = Button("Show eye markers", "EyeMarkers"), defaults = Button("Restore defaults", "LauncherDefaults");
    private readonly CheckBox hudFollow = new() { Name = "HudFollowView", AccessibleName = "HUD follows view", AccessibleDescription = HudHelp, Text = "On", AutoSize = true };
    private const string FieldOfViewHelp = "Field of view trims the edges of your view while you drive and renders a proportionally smaller picture, for more performance: at 70% the game draws about half the pixels. Objects keep their normal size, and the trimmed edges stay black. All edges trims the view evenly; Top and bottom (helmet) keeps the full width, like looking out of a helmet visor. Menus, loading screens and videos keep their full screen, a little less sharp at low values. The HUD keeps its place: if its edges fall in the trimmed area, make it smaller under VR HUD → Size. Applies to the next VR launch.";
    private const string HudPartsHelp = "Show HUD and the HUD parts replace the game's own HUD options (Options → HUD Options) in VR sessions; your game settings stay as they are.";
    private const string HudPlacementHelp = "With Follow view off, Distance sets how far ahead of your seat the HUD appears (it keeps the same apparent size), Size makes it smaller or larger, and Height and Sideways move it. Close and small, just in front of the dashboard or wheel, it looks like part of the cockpit; placed behind the dashboard it would float through it. The HUD moves as a whole, and one placement is used for every car. In the cockpit, Tab then H (Xbox controller: left stick click, then X) adjusts it live: Up / Down height, Left / Right distance, Shift with Left / Right sideways, + / − size, Enter saves; Controls → Seat → Panel controls sets the keys and buttons.";
    private readonly CheckBox hudShow = new() { Name = "HudShow", AccessibleName = "Show HUD", Text = "On", Checked = true, AutoSize = true },
        hudDial = HudPart("HudDial", "Dial"), hudMinimap = HudPart("HudMinimap", "Minimap"),
        hudCounters = HudPart("HudCounters", "Counters"), hudPositions = HudPart("HudPositions", "Position info");
    private readonly FlowLayoutPanel hudParts = new() { Name = "HudParts", AccessibleName = "HUD parts", AutoSize = true, WrapContents = true, Margin = Padding.Empty };
    private readonly DistanceSlider hudDistance = new("HudDistance", "HUD distance", DistanceSlider.HudMinimum, DistanceSlider.HudMaximum, 1m, DistanceSlider.HudSteps),
        screenDistance = new("ScreenDistance", "Screen distance", DistanceSlider.ScreenMinimum, DistanceSlider.ScreenMaximum, 1.5m, DistanceSlider.ScreenSteps);
    // Graphics -> VR HUD placement (HudPlacementFile.cs), shared with the seat panel's HUD page.
    private readonly ValueSlider hudSize = new("HudSize", HudPlacement.MinSize, HudPlacement.MaxSize, 100, HudPlacement.SizeStep, "%"),
        hudUp = new("HudHeight", HudPlacement.MinUp, HudPlacement.MaxUp, 0, suffix: " cm"),
        hudRight = new("HudSideways", -HudPlacement.MaxRight, HudPlacement.MaxRight, 0, suffix: " cm");
    private DateTime hudFileSeen;
    private readonly AppearanceSwitch modernInterface = new();
    private readonly RenderScaleSlider renderScale = new() { Name = "VrRenderScale", AccessibleName = "VR render scale" };
    // Graphics -> VR rendering -> Field of view and Crop (GRID2VR's, the bridge's -gasvrfov).
    private readonly RenderScaleSlider vrFieldOfView = new(FieldOfView.Minimum, 100, FieldOfView.SuggestedMinimum, $"{FieldOfView.SuggestedMinimum}% suggested minimum")
        { Name = "VrFieldOfView", AccessibleName = "VR field of view" };
    private readonly ComboBox vrFieldOfViewCrop = new() { Name = "VrFieldOfViewCrop", AccessibleName = "Field of view crop", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly Button refreshHeadset = Button("Refresh headset", "RefreshHeadset");
    private readonly Label vrSummary = TextLabel("");
    private HeadsetResolution? headsetResolution = HeadsetResolution.Load();
    private readonly Button recenter = Button("F10", "RecenterKey");
    private readonly Label recenterHint = TextLabel("");
    private readonly Button drivingBindings = Button("Driving controls…", "DrivingControls"), drivingLive = Button("Live input…", "DrivingLiveInputMain");
    private readonly Label drivingSummary = TextLabel("");
    private readonly CheckBox intro3d = new() { Name = "Intro3D", AccessibleName = "Show the pre-race intro in 3D", Text = "Show the pre-race intro in 3D", AutoSize = true };
    // Optional redrawn cockpit textures (CockpitTexturePack), shown when this build has a pack.
    private readonly CheckBox newCockpitTextures = new() { Name = "NewCockpitTextures", AccessibleName = "Use redrawn cockpit textures", Text = "Use redrawn cockpit textures", AutoSize = true };
    private readonly Button installCockpitTextures = Button("Download now", "InstallCockpitTextures"), removeCockpitTextures = Button("Remove", "RemoveCockpitTextures"),
        installCockpitFile = Button("Install from file…", "InstallCockpitTexturesFile");
    private readonly Label cockpitTextureStatus = TextLabel("");
    private bool cockpitTexturesInstalled, cockpitTextureBusy;
    // Controls -> Seat (SeatAdjustments): per-car head position in the cockpit view, in centimetres.
    private readonly ComboBox seatCar = Choice("SeatCar");
    private readonly NumericUpDown seatRight = SeatValue("SeatRight"), seatForward = SeatValue("SeatForward"), seatUp = SeatValue("SeatUp");
    private readonly Button resetSeat = Button("Reset this car", "ResetSeat"), resetAllSeats = Button("Reset all cars", "ResetAllSeats");
    private readonly Label seatSummary = TextLabel("");
    private readonly Button[] seatKeyButtons = SeatKeys.Actions.Select((_, i) => Button("", "SeatKey" + i)).ToArray();
    private readonly Button defaultSeatKeys = Button("Default keys", "DefaultSeatKeys");
    private int[] seatKeys = SeatKeys.Parse(SeatKeys.Default);
    private int capturingSeatKey = -1;
    private bool applyingSeat;
    // Settings → Paths and runtime → VR runtime (OpenXrRuntimes).
    private readonly ComboBox runtime = Choice("VrRuntime");
    // Settings → Paths and runtime → Skip intro / logos (GRID2VR's option; the bridge's -gasvrskipintro).
    private readonly CheckBox skipIntro = new() { Name = "SkipIntro", AccessibleName = "Skip intro / logos", Text = "On", AutoSize = true };
    // Settings → Diagnostics (GRID2VR's options): more detail in the session logs (the bridge's
    // -gasvrdiagnostics) and the in-VR FPS and GPU panel (-gasvrperformance).
    private readonly CheckBox diagnosticLogging = new() { Name = "DiagnosticLogging", AccessibleName = "Diagnostic logging", Text = "On", AutoSize = true };
    // Graphics -> VR rendering -> Classic colors: the lighter look of 0.2.0 and earlier (-gasvrclassiccolor).
    private readonly ComboBox textureFiltering = new() { Name = "TextureFiltering", AccessibleName = "Texture filtering", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox classicColor = new() { Name = "ClassicColor", AccessibleName = "Classic colors", Text = "On", AutoSize = true };
    // Graphics -> VR rendering -> Cockpit light: the game's cockpit cut eased at night, or by day too (-gasvrnightcockpit).
    private readonly ComboBox cockpitLight = new() { Name = "CockpitLight", AccessibleName = "Cockpit light", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox performanceDisplay = new() { Name = "PerformanceDisplay", AccessibleName = "Performance display", Text = "FPS + GPU usage (VR)", AutoSize = true };
    // GRID2VR's Controls -> Driving -> Force feedback (bridge/force_feedback.cpp).
    private readonly CheckBox ffbOverride = new() { Name = "ForceFeedbackOverride", AccessibleName = "Use launcher force feedback", Text = "Use launcher force feedback", AutoSize = true };
    private readonly ValueSlider ffbWeight = new("ForceFeedbackWeight", Choices.FfbMinimumWeight, 100, 100, suffix: "%");
    private readonly ValueSlider ffbStrength = new("ForceFeedbackStrength", 0, 100, 100, suffix: "%");
    private readonly ValueSlider ffbVibration = new("ForceFeedbackVibration", 0, 100, 100, suffix: "%");
    // Controls -> Driving -> Force feedback -> Controller rumble (bridge/game_device.cpp, -gasvrrumble).
    private readonly ValueSlider rumbleStrength = new("RumbleStrength", Choices.MinRumble, Choices.MaxRumble, Choices.DefaultRumble, Choices.RumbleStep, "%");
    internal const string RumbleHelp = "Controller rumble sets how strongly an Xbox controller rumbles. The game's own rumble is weak: " +
        "you mostly feel hard hits, hardly kerbs, gravel or scrapes. Above 100% weak rumble is about that many times stronger " +
        "and strong rumble rises towards full, so crashes still stand out. 100% is the game's own; the game's Vibration setting still applies. " +
        "300% by default. Launch VR, and Practice / Race on the desktop.";
    // Controls -> Driving -> Force feedback -> Engine and Braking (bridge/rumble.cpp, -gasvrrumblefx).
    private readonly ValueSlider engineRumble = new("EngineRumble", 0, 100, Choices.DefaultEngineRumble, Choices.EffectStep, "%");
    private readonly ValueSlider brakeRumble = new("BrakeRumble", 0, 100, Choices.DefaultBrakeRumble, Choices.EffectStep, "%");
    internal const string RumbleEffectsHelp = "The game has no rumble for the engine while you drive, or for braking. " +
        "Engine adds a hum that rises with the revs, and a pulse on the rev limiter; Braking adds rumble as you brake at speed, " +
        "and a fast pulse when a wheel locks or ABS works. 0% turns either off. Only a controller you drive with gets them. They come from the game's motion telemetry, " +
        "which the launcher keeps on this PC for the session; your own UDP telemetry (SimHub and the like, extradata 3) is read and still sent. " +
        "With D-BOX's software installed the game's D-BOX motion output is kept, and there is no engine or braking rumble. " +
        "Launch VR, and Practice / Race on the desktop.";
    // Controls -> Driving -> Cockpit steering wheel (CockpitWheels, bridge/wheel_rotation.cpp).
    private readonly ComboBox cockpitWheel = new() { Name = "CockpitWheel", AccessibleName = "Cockpit steering wheel", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly NumericUpDown wheelRotation = new()
    {
        Name = "WheelRotation", AccessibleName = "Your wheel's rotation in degrees", Minimum = CockpitWheels.MinRotation, Maximum = CockpitWheels.MaxRotation,
        Increment = 10, Value = CockpitWheels.DefaultRotation, Width = 80,
    };
    private readonly CheckBox steeringCorrections = new()
    {
        Name = "RemoveSteeringCorrections", AccessibleName = "Remove artificial steering corrections", Text = "Remove artificial corrections", Checked = true, AutoSize = true,
    };
    internal const string SteeringCorrectionsHelp = "As the car moves, the game adds its own corrections to the cockpit wheel's animation, " +
        "up to half its lock either way, so the wheel and the driver's hands shake. When on, the wheel follows your steering alone, " +
        "still smoothed as the game smooths it (on by default). Handling and force feedback are unchanged. Works with every Cockpit wheel choice. VR launches only.";
    internal const string CockpitWheelHelp = "The game turns the steering wheel in the cockpit about 90° each way at full lock, whatever your wheel's rotation. " +
        "Set Your wheel's rotation to the rotation in your wheel's driver software (G HUB, Fanatec, Thrustmaster), lock to lock. " +
        "Hide driver hides the driver in the cockpit view and turns the wheel as far as your own. " +
        "Follow keeps the driver: the wheel turns with yours, degree for degree, up to the game's full lock, and stays there as you turn further. " +
        "VR launches only.";
    internal const string ForceFeedbackHelp = "When on, the VR renderer adjusts the force GRID Autosport sends to your wheel. " +
        "Wheel weight scales the steady steering force, Vibration the kerbs, road surface and impacts, and Strength both. " +
        "100% is the game's force unchanged. The game's own force feedback settings still apply and are not changed. " +
        "Applies to the next Launch VR; the desktop Launch is the unmodified game.";
    private readonly Label runtimeStatus = TextLabel("");
    // Settings → VR compatibility: OpenXR add-on layers disabled by remembered choices (VrApiLayers.cs).
    private readonly Label layerBypassSummary = TextLabel("");
    private readonly Button manageLayers = Button("Manage layer bypasses…", "ManageVrCompatibility");
    private readonly CheckBox keepHorizonLevel = new() { Name = "KeepHorizonLevel", Text = "Keep horizon level when recentering", Checked = true, AutoSize = true };
    private int recenterKey = 121, recenterModifiers;
    // GRID2VR's controller / wheel recenter button (DeviceRecenter).
    private readonly Button bindRecenterDevice = Button("Bind controller / wheel…", "RecenterDevice"), clearRecenterDevice = Button("Clear", "ClearRecenterDevice");
    private readonly Label deviceRecenterHint = TextLabel("No controller / wheel button.");
    private DrivingBinding? recenterDevice;
    private bool capturingRecenter;
    // Flat screen toggle (FlatScreen, DiRT3VR's Toggle VR): its key and controller / wheel button.
    private readonly Button flatKeyButton = Button("F6", "FlatScreenKey");
    private readonly Label flatHint = TextLabel("");
    private readonly Button bindFlatDevice = Button("Bind controller / wheel…", "FlatScreenDevice"), clearFlatDevice = Button("Clear", "ClearFlatScreenDevice");
    private readonly Label deviceFlatHint = TextLabel("No controller / wheel button.");
    private int flatKey = FlatScreen.DefaultKey, flatModifiers;
    private DrivingBinding? flatDevice;
    private bool capturingFlat;
    private readonly Button desktop = Button("Launch", "LaunchDesktop"), vr = Button("Launch VR", "LaunchVR"),
        save = Button("Save settings", "SaveSettings"), recover = Button("Restore original files", "RestoreOriginalFiles"),
        logs = Button("Open logs", "OpenLogs"), end = Button("End session", "EndSession");
    private bool ending;
    private bool desktopSession; // The running session is desktop Launch with Practice / Race.
    private readonly ProfilePanel profiles = new(ProfileService.Open());
    // Launcher Practice / Race (RaceSession): the event the next Launch VR starts.
    private sealed record Option(string Id, string Label) { public override string ToString() => Label; }
    private readonly ComboBox launchMode = Choice("LaunchMode"), car = Choice("SessionCar"), track = Choice("SessionTrack"), opponentCars = Choice("OpponentCars"),
        timeOfDay = Choice("TimeOfDay");
    private readonly NumericUpDown laps = Count("Laps", RaceSession.MaxLaps), opponents = Count("Opponents", RaceSession.MaxOpponents);
    private readonly Label sessionSummary = TextLabel("");
    private readonly CheckBox vrCockpit = new() { Name = "VrCockpit", AccessibleName = "Start in the cockpit view", Text = "Start in the cockpit view", Checked = true, AutoSize = true };
    private ContentCatalog catalog = ContentCatalog.Empty;
    private string? catalogFolder;
    // chosenTime keeps Night while a route without a night version shows Day.
    private string chosenCar = RaceSession.DefaultCar, chosenTrack = RaceSession.DefaultTrack, chosenTime = "day";
    private bool applying;
    private readonly ToolTip tips = new() { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 15000, ShowAlways = true };
    private readonly List<SectionHeader> sectionHeaders = [];
    private LauncherWindow window = new();
    private Choices saved = new();
    private bool windowLoaded, testing, supervising, recovering;
    private CancellationTokenSource? cleanupLifetime;
    // GRID2VR's launch progress window, fed by the supervisor's vr-launch.json (VrLaunchStatus).
    private LaunchProgressForm? launchProgress;
    private readonly System.Windows.Forms.Timer launchTimer = new() { Interval = 500 };
    private (int Id, DateTime StartedUtc)? launchSupervisor;
    private VrLaunchStatus? launchStatus;
    internal LaunchProgressForm? LaunchProgressWindow => launchProgress;
    private string? recoveryError;

    internal ModernTabs Tabs { get; }
    internal IReadOnlyList<SectionHeader> SectionHeaders => sectionHeaders;
    internal LauncherWindow WindowPreferences => window;

    public MainForm(string? folder, string? probe, string? renderer)
    {
        gameFolder = folder; probePath = probe; rendererPath = renderer;
        Text = Branding.Title + " — " + BuildInfo.Channel; Font = new Font("Segoe UI", 10);
        KeyPreview = true; AutoScaleMode = AutoScaleMode.Dpi; MinimumSize = new Size(560, 540);
        ClientSize = new Size(900, 720); StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 5 };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var size in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.AutoSize })
            layout.RowStyles.Add(new(size, size == SizeType.Percent ? 100 : 0));
        var title = TextLabel(Branding.Title); title.Font = new Font(Font.FontFamily, 20, FontStyle.Bold);
        var channel = TextLabel(BuildInfo.Channel + " " + BuildInfo.Version); channel.Name = "Channel"; channel.Tag = "hint"; channel.Margin = new Padding(8, 0, 8, 0);
        var help = new Button { Text = "?", Name = "HelpAbout", AccessibleName = "Help / About", Size = new Size(36, 36), Anchor = AnchorStyles.Right };
        help.Click += (_, _) => ShowAbout();
        HelpRequested += (_, e) => { e.Handled = true; ShowAbout(); };
        layout.Controls.Add(new LauncherHeader(Branding.Logo(64), title, channel, viewPicker, help));
        state.Margin = new Padding(0, 8, 0, 16); layout.Controls.Add(state);
        Tabs = new ModernTabs { Name = "LauncherTabs", Dock = DockStyle.Fill };
        layout.Controls.Add(Tabs);

        // Launcher: Main (the session) and Difficulty (Practice and Race), as the Controls tab's pages.
        var launcherPage = new TabPage("Launcher") { Name = "LauncherPage", Padding = new Padding(8) };
        var sessionTabs = new ModernTabs { Name = "SessionTabs", Dock = DockStyle.Fill };
        launcherPage.Controls.Add(sessionTabs); Tabs.TabPages.Add(launcherPage);
        var launcherColumns = Columns(Page(sessionTabs, "Main")); var launcher = launcherColumns.First;
        Section(launcher, "Session");
        launchMode.Items.AddRange([new Option("Normal", "Normal"), new Option("Practice", "Practice"), new Option("Race", "Race")]);
        opponentCars.Items.AddRange([new Option("same", "Same car"), new Option("class", "Same discipline"), new Option("mixed", "Mixed")]);
        timeOfDay.Items.AddRange([new Option("day", "Day"), new Option("night", "Night")]); timeOfDay.SelectedIndex = 0;
        Field(launcher, "Launch mode", launchMode);
        Field(launcher, "Car", car);
        Field(launcher, "Track", track);
        Field(launcher, "Time of day", timeOfDay);
        Field(launcher, "Laps", laps);
        Field(launcher, "Opponents", opponents);
        Field(launcher, "Opponent cars", opponentCars);
        Field(launcher, "Camera", vrCockpit);
        sessionSummary.Name = "SessionSummary"; sessionSummary.Tag = "hint";
        launcher.Controls.Add(sessionSummary);
        launcher.Controls.Add(TextLabel("Normal opens the game's own menus, where you choose cars and events. Practice starts the selected car and track on your own; Race adds 1–11 computer-controlled opponents. Practice and Race apply to Launch VR and to Launch on the desktop. Pause with the game's pause button (Esc, or Start on a controller) to restart or quit; Quit closes the game, and the launcher restores the original files."));
        launcher.Controls.Add(TextLabel("Launch VR starts GRID Autosport through Steam with the VR renderer. The startup videos, loading screens and menus appear on a screen in front of your seat; races are in stereo with head tracking. Finish with Quit in the game: the launcher then restores the original game files. After an interrupted session, choose Restore original files."));
        launcher = launcherColumns.Second;
        Section(launcher, "Before you launch");
        launcher.Controls.Add(TextLabel("Connect your headset to its 32-bit OpenXR runtime, for example Virtual Desktop, before Launch VR. The launcher checks the runtime first and stops if no headset answers."));
        launcher.Controls.Add(TextLabel("Launch starts the game on the desktop. With Normal it is the unmodified game; with Practice or Race the launcher adds the session's files, as for VR, and restores the original files when the game exits."));

        InitializeDifficulty(Page(sessionTabs, "Difficulty"));

        var graphicsColumns = Columns(Page(Tabs, "Graphics")); var graphics = graphicsColumns.First;
        InitializeGraphicsPreset(graphics);
        Section(graphics, "VR rendering");
        Field(graphics, "VR render scale", renderScale);
        graphics.Controls.Add(refreshHeadset);
        vrSummary.Name = "VrResolutionSummary"; vrSummary.Tag = "hint";
        Field(graphics, "Next VR launch", vrSummary);
        graphics.Controls.Add(TextLabel("100% renders each eye at the connected headset's recommended resolution. Lower values trade detail for performance; higher values sharpen the image and use more GPU time and memory. Headset output stays at 100%. The launcher reads the headset's resolution before every VR launch."));
        Field(graphics, "Field of view", vrFieldOfView);
        foreach (var (id, label) in FieldOfView.Labels) vrFieldOfViewCrop.Items.Add(new Option(id, label));
        vrFieldOfViewCrop.SelectedIndex = 0;
        Field(graphics, "Crop", vrFieldOfViewCrop);
        graphics.Controls.Add(TextLabel(FieldOfViewHelp));
        foreach (var (id, label) in TextureFilters.Labels) textureFiltering.Items.Add(new Option(id, label));
        textureFiltering.SelectedIndex = 1;
        Field(graphics, "Texture filtering", textureFiltering);
        graphics.Controls.Add(TextLabel("The game filters most surfaces at only 4x anisotropic, which blurs building walls, barriers and the road at steep angles. 16x anisotropic keeps them sharp. Steadier distance also softens distant textures slightly, so fine detail flickers less. Applies to the next VR launch."));
        Field(graphics, "Classic colors", classicColor);
        graphics.Controls.Add(TextLabel("The headset shows the game's colors as a monitor does. Classic colors keeps the lighter, lower-contrast look of version 0.2.0 and earlier. Applies to the next VR launch."));
        foreach (var (id, label) in CockpitLights.Labels) cockpitLight.Items.Add(new Option(id, label));
        cockpitLight.SelectedIndex = 2;
        Field(graphics, "Cockpit light", cockpitLight);
        graphics.Controls.Add(TextLabel("The game draws the parts of the car's interior that get little light pure black: at night nearly the whole cockpit, by day the parts in shade. Always (default) keeps the dashboard, steering wheel, your arms and the seats visible: in night races faintly, lit by the night around you and a little more, and in day races in shade and tunnels, while sunlit parts look as before. At night does this only in night races. Off keeps the game's own cockpit. Applies to the next VR launch."));
        InitializeDesktopGraphics(graphics);
        if (CockpitTexturePack.Current is { } pack)
        {
            Section(graphics, "Cockpit textures");
            Field(graphics, "Cockpit", newCockpitTextures);
            cockpitTextureStatus.Name = "CockpitTextureStatus"; cockpitTextureStatus.Tag = "hint";
            graphics.Controls.Add(cockpitTextureStatus);
            var cockpitActions = new FlowLayoutPanel { Name = "CockpitTextureActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
            cockpitActions.Controls.AddRange([installCockpitTextures, installCockpitFile, removeCockpitTextures]);
            graphics.Controls.Add(cockpitActions);
            graphics.Controls.Add(TextLabel($"Sharper, AI-redrawn cockpit artwork for {pack.Cars} cars at 2048 x 2048 (the originals are 512 x 512). It is an optional {pack.SizeLabel} download from this project's GitHub releases, made the first time you launch VR with it on (or Download now); Install from file… takes a copy of {pack.Asset} instead. Markings and materials can differ slightly from the originals. Game files are not changed: the VR renderer swaps the textures in memory, and untick to use the originals again. Applies to the next VR launch."));
        }
        graphics = graphicsColumns.Second;
        Section(graphics, "VR HUD");
        Field(graphics, "Show HUD", hudShow);
        hudParts.Controls.AddRange([hudDial, hudMinimap, hudCounters, hudPositions]);
        Field(graphics, "HUD parts", hudParts);
        Field(graphics, "Distance", hudDistance);
        Field(graphics, "Size", hudSize);
        Field(graphics, "Height", hudUp);
        Field(graphics, "Sideways", hudRight);
        Field(graphics, "Follow view", hudFollow);
        graphics.Controls.Add(TextLabel(HudPartsHelp));
        graphics.Controls.Add(TextLabel(HudPlacementHelp));
        graphics.Controls.Add(TextLabel(HudHelp));
        Section(graphics, "VR screen");
        Field(graphics, "Distance", screenDistance);
        Field(graphics, "Intro shots", intro3d);
        graphics.Controls.Add(TextLabel("Startup videos, loading screens, menus and the pause menu appear on a 16:9 screen fixed in front of your seat, up to 2.4 m wide; further back makes it smaller in view, and it stays in place until you recenter. The pre-race intro shots use it too, unless Intro shots is on: then they are shown in 3D, without the game's 2D info panel. Finish cameras and results always use the screen. Applies to the next VR launch."));
        InitializeQualityEditors(graphics);

        // GRID2VR's Controls tab: VR now; Seat and Driving join it with their own launcher items.
        var controlPage = new TabPage("Controls") { Name = "ControlsPage", Padding = new Padding(8) };
        var controlTabs = new ModernTabs { Name = "ControlTabs", Dock = DockStyle.Fill };
        controlPage.Controls.Add(controlTabs); Tabs.TabPages.Add(controlPage);
        var controls = Page(controlTabs, "VR");
        Section(controls, "Keyboard shortcuts");
        Field(controls, "Recenter", recenter);
        recenterHint.Name = "RecenterHint"; controls.Controls.Add(recenterHint);
        Field(controls, "Flat screen", flatKeyButton);
        flatHint.Name = "FlatScreenHint"; controls.Controls.Add(flatHint);
        controls.Controls.Add(TextLabel("Click a key above to change it before launching, then press the new key with any Ctrl, Alt or Shift; Backspace leaves Flat screen without a key. Press Escape to cancel. Save settings or launch to keep it; it applies to the next VR session. The game's own F11 recenter keeps working."));
        Section(controls, "Controller / wheel buttons");
        deviceRecenterHint.Name = "RecenterDeviceHint"; deviceRecenterHint.Tag = "hint"; Field(controls, "Recenter", deviceRecenterHint);
        var recenterButtons = new FlowLayoutPanel { Name = "RecenterDeviceButtons", AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        recenterButtons.Controls.Add(bindRecenterDevice); recenterButtons.Controls.Add(clearRecenterDevice);
        controls.Controls.Add(recenterButtons);
        deviceFlatHint.Name = "FlatScreenDeviceHint"; deviceFlatHint.Tag = "hint"; Field(controls, "Flat screen", deviceFlatHint);
        var flatButtons = new FlowLayoutPanel { Name = "FlatScreenDeviceButtons", AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        flatButtons.Controls.Add(bindFlatDevice); flatButtons.Controls.Add(clearFlatDevice);
        controls.Controls.Add(flatButtons);
        controls.Controls.Add(TextLabel("A button or hat direction on an Xbox controller or a wheel that recenters, or switches the flat screen, as its key does, alongside it. The launcher watches them while the game runs."));
        Section(controls, "Recenter alignment");
        controls.Controls.Add(keepHorizonLevel);
        controls.Controls.Add(TextLabel("Reset your position and forward direction without changing the horizon. Untick to align pitch and roll to your current head pose too. Applies on the next VR launch."));
        // GRID2VR's Driving page: bindings window (wizard, calibration, profiles) and live input.
        var driving = Page(controlTabs, "Driving");
        Section(driving, "Driving controls");
        drivingSummary.Name = "DrivingSummary"; drivingSummary.Tag = "hint";
        Field(driving, "Launcher bindings", drivingSummary);
        var drivingActions = new FlowLayoutPanel { Name = "DrivingActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        drivingActions.Controls.AddRange([drivingBindings, drivingLive]);
        driving.Controls.Add(drivingActions);
        driving.Controls.Add(TextLabel(DrivingControls.RuntimeNotice));
        driving.Controls.Add(TextLabel("Driving controls… opens the bindings: the binding wizard, one action at a time with Key… or Device…, calibration (deadzone, saturation, direction), the Xbox preset and saved profiles. Live input… shows every connected controller, wheel and pedal set as you move it, with a rumble / force feedback test."));
        Section(driving, "Force feedback");
        Field(driving, "Launcher settings", ffbOverride);
        Field(driving, "Wheel weight", ffbWeight);
        Field(driving, "Strength", ffbStrength);
        Field(driving, "Vibration", ffbVibration);
        driving.Controls.Add(TextLabel(ForceFeedbackHelp));
        Field(driving, "Controller rumble", rumbleStrength);
        driving.Controls.Add(TextLabel(RumbleHelp));
        Field(driving, "Engine", engineRumble);
        Field(driving, "Braking", brakeRumble);
        driving.Controls.Add(TextLabel(RumbleEffectsHelp));
        Section(driving, "Cockpit steering wheel");
        foreach (var (id, label) in CockpitWheels.Labels) cockpitWheel.Items.Add(new Option(id, label));
        cockpitWheel.SelectedIndex = 0;
        Field(driving, "Cockpit wheel", cockpitWheel);
        Field(driving, "Your wheel's rotation (°)", wheelRotation);
        driving.Controls.Add(TextLabel(CockpitWheelHelp));
        Field(driving, "Steering corrections", steeringCorrections);
        driving.Controls.Add(TextLabel(SteeringCorrectionsHelp));

        var seat = Page(controlTabs, "Seat");
        Section(seat, "Seat position");
        Field(seat, "Car", seatCar);
        Field(seat, "Right (cm)", seatRight);
        Field(seat, "Forward (cm)", seatForward);
        Field(seat, "Height (cm)", seatUp);
        var seatActions = new FlowLayoutPanel { Name = "SeatActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        seatActions.Controls.AddRange([resetSeat, resetAllSeats]);
        seat.Controls.Add(seatActions);
        seatSummary.Name = "SeatSummary"; seatSummary.Tag = "hint"; seat.Controls.Add(seatSummary);
        seat.Controls.Add(TextLabel("Moves your head from the game's own cockpit position for the chosen car, up to 50 cm each way. It applies in the cockpit view only, in VR. Changes here are saved at once and apply to the next VR launch."));
        InitializePanelControls(seat);

        var settingColumns = Columns(Page(Tabs, "Settings")); var settings = settingColumns.First;
        Section(settings, "Paths and runtime");
        Field(settings, "Game folder", gamePath);
        settings.Controls.Add(browse);
        settings.Controls.Add(TextLabel("Uses your GRID Autosport installation: the Steam version, or GRIDAutosport.exe 1.0.103.1840 from 2014 in any folder. A modified copy of either executable is accepted too, untested. The VR files are added only for a VR session and removed when it ends."));
        runtime.Items.AddRange(OpenXrRuntimes.Choices.Cast<object>().ToArray());
        runtime.SelectedItem = OpenXrRuntimes.Default;
        runtime.FormattingEnabled = true;
        runtime.Format += (_, e) => { if (e.ListItem is OpenXrRuntimes.Default) e.Value = OpenXrRuntimes.DefaultLabel; };
        Field(settings, "VR runtime", runtime);
        runtimeStatus.Name = "VrRuntimeStatus"; runtimeStatus.Tag = "hint"; settings.Controls.Add(runtimeStatus);
        settings.Controls.Add(TextLabel("OpenXR (system Default) uses this PC's 32-bit OpenXR runtime. VDXR connects through Virtual Desktop (keep SteamVR closed); SteamVR connects through SteamVR. The choice applies to the headset check and the next VR launch only; the system default is unchanged."));
        Field(settings, "Skip intro / logos", skipIntro);
        settings.Controls.Add(TextLabel("Skips the two startup logo videos when the game starts in VR. Practice and Race have none; the career's discipline videos and the pre-race intro shots still play. Applies to the next VR launch."));
        Section(settings, "Diagnostics");
        Field(settings, "Diagnostic logging", diagnosticLogging);
        Field(settings, "Performance display", performanceDisplay);
        settings.Controls.Add(TextLabel("Diagnostic logging records frame rate and GPU usage each second, plus your graphics card, Windows version and OpenXR runtime. The performance display shows live readings below your view in VR. Both apply to the next VR launch."));
        var history = Button("Log history", "LogHistory");
        history.Click += (_, _) => OpenLogs(Installation.SessionDirectory);
        settings.Controls.Add(history);
        settings.Controls.Add(TextLabel($"Open logs shows the latest session. Log history shows all retained sessions. The launcher keeps the newest {DataCleanup.KeepNewest} sessions and everything from the last {DataCleanup.KeepDays} days. It deletes older sessions only after verifying recovery."));
        Section(settings, "Headset check");
        settings.Controls.Add(TextLabel("Check the 32-bit OpenXR runtime, or show a marker in each eye for up to 20 seconds. Connect your headset first."));
        var probeActions = new FlowLayoutPanel { Name = "HeadsetCheckActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        var probeLogs = Button("Headset logs", "HeadsetLogs");
        probeLogs.Click += (_, _) => OpenLogs(Installation.LogDirectory);
        probeActions.Controls.AddRange([query, pattern, probeLogs]);
        settings.Controls.Add(probeActions);
        if (probePath is null) settings.Controls.Add(TextLabel(@"Place AutosportXRProbe.exe in this package's probe folder to enable these checks."));
        Section(settings, "VR compatibility");
        layerBypassSummary.Name = "VrCompatibilitySummary";
        settings.Controls.Add(layerBypassSummary); settings.Controls.Add(manageLayers);
        settings.Controls.Add(TextLabel("If an OpenXR add-on such as ReShade or OBS Mirror stops VR from starting, Launch VR names it and offers to disable it for GRID Autosport VR only. Other applications keep their settings."));
        UpdateLayerBypassSummary();
        settings = settingColumns.Second;
        Section(settings, "Launcher preferences");
        Field(settings, "Modern interface", modernInterface);
        settings.Controls.Add(TextLabel("Preview the red-accented Modern interface, or switch off for Classic. Both follow Windows light/dark and high-contrast settings. Save settings or launch to keep your choice."));
        settings.Controls.Add(defaults);
        settings.Controls.Add(TextLabel("Reset launcher choices. Save settings or launch to keep the reset. Game files and settings are unchanged."));

        // Profile: separate careers (Profiles.cs, bridge profile_storage.cpp), as GRID2VR's Profile tab.
        var profilePage = Page(Tabs, "Profile");
        Section(profilePage, "Career profiles");
        profilePage.Controls.Add(profiles);
        profiles.GameFolder = () => gameFolder;
        ProfileService.GameFolder = () => gameFolder;
        Tabs.SelectedIndexChanged += (_, _) => { if (Tabs.SelectedTab?.Text == "Profile") profiles.Reload(); };
        Shown += (_, _) => profiles.Reload();

        notice.Margin = new Padding(0, 10, 0, 8); layout.Controls.Add(notice);
        end.Visible = false;
        layout.Controls.Add(new LauncherFooter(desktop, vr, save, recover, logs, end));
        Controls.Add(layout);
        void FitStatusLabels()
        {
            var width = Math.Max(1, layout.ClientSize.Width - layout.Padding.Horizontal);
            state.FitWidth(width); notice.FitWidth(width);
        }
        layout.SizeChanged += (_, _) => FitStatusLabels(); FitStatusLabels();

        desktop.Click += async (_, _) =>
        {
            if (!SaveChoices(false)) return;
            if (!DesktopGameIdle() || !ApplyDesktopGraphics()) return;
            // Normal starts the unmodified game, unless a career profile is selected: its saves need the VR renderer.
            if (Current.LaunchMode == "Normal" && !ProfileSelected()) RunDesktop(); else await RunVrAsync(desktop: true);
        };
        vr.Click += async (_, _) => await RunVrAsync();
        save.Click += (_, _) => SaveChoices(true);
        recover.Click += async (_, _) => await RecoverAsync();
        logs.Click += (_, _) => OpenLogs();
        end.Click += async (_, _) => await EndSessionAsync();
        browse.Click += (_, _) => ChooseGame();
        query.Click += async (_, _) => await RunProbeAsync(false);
        pattern.Click += async (_, _) => await RunProbeAsync(true);
        manageLayers.Click += (_, _) => { using var dialog = new VrCompatibilityForm(); dialog.ShowDialog(this); UpdateLayerBypassSummary(); };
        Activated += (_, _) => UpdateLayerBypassSummary();
        defaults.Click += (_, _) => { ApplyChoices(new Choices()); notice.Text = "Launcher defaults restored. Save settings or launch to keep them."; };
        hudFollow.CheckedChanged += (_, _) => ChoiceEdited();
        foreach (var hud in new[] { hudShow, hudDial, hudMinimap, hudCounters, hudPositions })
            hud.CheckedChanged += (_, _) => ChoiceEdited();
        hudDistance.ValueChanged += (_, _) => ChoiceEdited();
        hudSize.ValueChanged += (_, _) => ChoiceEdited();
        hudUp.ValueChanged += (_, _) => ChoiceEdited();
        hudRight.ValueChanged += (_, _) => ChoiceEdited();
        Activated += (_, _) => ReloadHudPlacement();
        screenDistance.ValueChanged += (_, _) => ChoiceEdited();
        intro3d.CheckedChanged += (_, _) => ChoiceEdited();
        skipIntro.CheckedChanged += (_, _) => ChoiceEdited();
        diagnosticLogging.CheckedChanged += (_, _) => ChoiceEdited();
        performanceDisplay.CheckedChanged += (_, _) => ChoiceEdited();
        classicColor.CheckedChanged += (_, _) => ChoiceEdited();
        cockpitLight.SelectedIndexChanged += (_, _) => ChoiceEdited();
        textureFiltering.SelectedIndexChanged += (_, _) => ChoiceEdited();
        ffbOverride.CheckedChanged += (_, _) => { RefreshForceFeedback(); ChoiceEdited(); };
        cockpitWheel.SelectedIndexChanged += (_, _) => { RefreshCockpitWheel(); ChoiceEdited(); };
        wheelRotation.ValueChanged += (_, _) => ChoiceEdited();
        steeringCorrections.CheckedChanged += (_, _) => ChoiceEdited();
        RefreshCockpitWheel();
        foreach (var slider in new[] { ffbWeight, ffbStrength, ffbVibration, rumbleStrength, engineRumble, brakeRumble }) slider.ValueChanged += (_, _) => ChoiceEdited();
        RefreshForceFeedback();
        runtime.SelectedIndexChanged += (_, _) => { UpdateRuntimeStatus(); ChoiceEdited(); };
        seatCar.SelectedIndexChanged += (_, _) => ShowSeat();
        for (var i = 0; i < seatKeyButtons.Length; ++i)
        {
            var index = i;
            seatKeyButtons[i].Click += (_, _) => { capturingSeatKey = index; seatKeyButtons[index].Text = "Press a key…"; notice.Text = $"Press the new key for {SeatKeys.Actions[index]}, or Escape to cancel."; };
            seatKeyButtons[i].LostFocus += (_, _) => { if (capturingSeatKey == index) { capturingSeatKey = -1; UpdateSeatKeys(); } };
        }
        defaultSeatKeys.Click += (_, _) =>
        {
            seatKeys = SeatKeys.Parse(SeatKeys.Default); UpdateSeatKeys();
            ShowPanelControls(Current with { PanelPad = PanelPad.Default });
            ChoiceEdited();
            notice.Text = "Panel keys and controller buttons reset (Tab, the arrows, - and +, H; left stick click, D-pad, LB / RB, LT / RT, X, A, B, Y). Save settings or launch to keep them.";
        };
        foreach (var value in new[] { seatRight, seatForward, seatUp }) value.ValueChanged += (_, _) => SeatEdited();
        resetSeat.Click += (_, _) => { applyingSeat = true; seatRight.Value = seatForward.Value = seatUp.Value = 0; applyingSeat = false; SeatEdited(); };
        resetAllSeats.Click += (_, _) =>
        {
            try { SeatAdjustments.Save(new SortedDictionary<string, SeatOffset>()); notice.Text = "Seat positions reset for every car."; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Seat: " + error.Message; }
            ShowSeat();
        };
        newCockpitTextures.CheckedChanged += (_, _) => ChoiceEdited();
        installCockpitTextures.Click += async (_, _) => await EnsureCockpitTexturesAsync();
        installCockpitFile.Click += async (_, _) =>
        {
            using var open = new OpenFileDialog { Title = "Cockpit texture pack", Filter = $"{CockpitTexturePack.Current?.Asset}|{CockpitTexturePack.Current?.Asset}|ZIP files (*.zip)|*.zip" };
            if (open.ShowDialog(this) == DialogResult.OK) await EnsureCockpitTexturesAsync(open.FileName);
        };
        removeCockpitTextures.Click += async (_, _) => await RemoveCockpitTexturesAsync();
        drivingBindings.Click += (_, _) =>
        {
            try
            {
                using var dialog = new DrivingControlsForm();
                if (dialog.ShowDialog(this) == DialogResult.OK) notice.Text = "Driving controls saved. They apply on the next VR launch.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Driving controls: " + error.Message; }
            UpdateDrivingSummary();
        };
        drivingLive.Click += (_, _) =>
        {
            try
            {
                using var monitor = new DrivingInputMonitor(DrivingControls.Load().Bindings);
                monitor.ShowDialog(this);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Live input: " + error.Message; }
        };
        UpdateDrivingSummary();
        renderScale.ValueChanged += (_, _) => { UpdateVrSummary(); GraphicsEdited(); ChoiceEdited(); };
        vrFieldOfView.ValueChanged += (_, _) => { UpdateVrSummary(); ChoiceEdited(); };
        vrFieldOfViewCrop.SelectedIndexChanged += (_, _) => { UpdateVrSummary(); ChoiceEdited(); };
        refreshHeadset.Click += async (_, _) => await RunProbeAsync(false);
        recenter.Click += (_, _) => { capturingRecenter = true; recenter.Text = "Press a key…"; notice.Text = "Press the new recenter key, or Escape to cancel."; EnableActions(); };
        recenter.LostFocus += (_, _) => { if (capturingRecenter) { capturingRecenter = false; UpdateRecenterLabel(); EnableActions(); } };
        keepHorizonLevel.CheckedChanged += (_, _) => ChoiceEdited();
        bindRecenterDevice.Click += (_, _) =>
        {
            try
            {
                using var dialog = new DrivingBindingForm("Recenter", false, deviceButtonOnly: true);
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Bindings.FirstOrDefault() is not { } binding) return;
                DeviceRecenter.Validate(binding);
                recenterDevice = binding with { Action = "Recenter" }; UpdateDeviceRecenter(); ChoiceEdited();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Recenter button: " + error.Message; }
        };
        clearRecenterDevice.Click += (_, _) => { recenterDevice = null; UpdateDeviceRecenter(); ChoiceEdited(); };
        flatKeyButton.Click += (_, _) => { capturingFlat = true; flatKeyButton.Text = "Press a key…"; notice.Text = "Press the new flat screen key, Backspace for no key, or Escape to cancel."; EnableActions(); };
        flatKeyButton.LostFocus += (_, _) => { if (capturingFlat) { capturingFlat = false; UpdateFlatLabel(); EnableActions(); } };
        bindFlatDevice.Click += (_, _) =>
        {
            try
            {
                using var dialog = new DrivingBindingForm(FlatScreen.Action, false, deviceButtonOnly: true);
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Bindings.FirstOrDefault() is not { } binding) return;
                var bound = binding with { Action = FlatScreen.Action };
                DeviceRecenter.Validate(bound, FlatScreen.Action);
                flatDevice = bound; UpdateDeviceFlat(); ChoiceEdited();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Flat screen button: " + error.Message; }
        };
        clearFlatDevice.Click += (_, _) => { flatDevice = null; UpdateDeviceFlat(); ChoiceEdited(); };
        foreach (var combo in new[] { launchMode, car, track, opponentCars })
            combo.SelectedIndexChanged += (_, _) => SessionEdited();
        timeOfDay.SelectedIndexChanged += (_, _) =>
        {
            if (applying) return;
            if (NightOnTrack && timeOfDay.SelectedItem is Option o) chosenTime = o.Id;
            ChoiceEdited();
        };
        laps.ValueChanged += (_, _) => SessionEdited();
        vrCockpit.CheckedChanged += (_, _) => ChoiceEdited();
        opponents.ValueChanged += (_, _) => SessionEdited();
        modernInterface.CheckedChanged += (_, _) =>
        {
            LauncherAppearance.Modern = modernInterface.Checked;
            LauncherAppearance.Apply(this);
            ChoiceEdited();
        };
        InitializeViews();
        launchTimer.Tick += (_, _) => PollLaunchStatus();
        FormClosed += (_, _) => { launchTimer.Stop(); launchTimer.Dispose(); launchProgress?.Dispose(); };
        ConfigureTooltips(help);
        LoadChoices();
        RefreshInstallation();
        Shown += async (_, _) => await RefreshCockpitTexturesAsync();
        Disposed += (_, _) => { cleanupLifetime?.Cancel(); cleanupLifetime?.Dispose(); cleanupLifetime = null; };
        Shown += async (_, _) =>
        {
            if (SelfTesting) return;
            cleanupLifetime = new();
            var token = cleanupLifetime.Token;
            await CheckUpdatesAtStartup();
            if (!token.IsCancellationRequested && gameFolder is { } folder)
                _ = Task.Run(() => DataCleanup.WhileOpen(folder, token), token);
        };
    }

    private Choices Current => WithDesktopGraphics(WithDifficulty(new(hudFollow.Checked, modernInterface.Checked, renderScale.Value, recenterKey, recenterModifiers, keepHorizonLevel.Checked,
        (launchMode.SelectedItem as Option)?.Id ?? "Normal", chosenCar, chosenTrack, (int)laps.Value, (int)opponents.Value,
        (opponentCars.SelectedItem as Option)?.Id ?? "same", vrCockpit.Checked,
        hudShow.Checked, hudDial.Checked, hudMinimap.Checked, hudCounters.Checked, hudPositions.Checked, hudDistance.Value, screenDistance.Value, intro3d.Checked, recenterDevice,
        newCockpitTextures.Checked, SeatKeys.Format(seatKeys), runtime.SelectedItem as string ?? OpenXrRuntimes.Default, skipIntro.Checked,
        ffbOverride.Checked, ffbStrength.Value, ffbWeight.Value, ffbVibration.Value, graphicsQuality, MsaaChoice,
        diagnosticLogging.Checked, performanceDisplay.Checked, classicColor.Checked,
        (textureFiltering.SelectedItem as Option)?.Id ?? TextureFilters.Sharp, (cockpitLight.SelectedItem as Option)?.Id ?? CockpitLights.Always, chosenTime))) with
        { HudSize = hudSize.Value, HudRight = hudRight.Value, HudUp = hudUp.Value, VrFieldOfView = vrFieldOfView.Value, VrFieldOfViewCrop = FieldOfViewCrop,
          PanelPad = PanelPadChoice, PanelWheel = PanelWheelChoice, FlatKey = flatKey, FlatModifiers = flatModifiers, FlatDevice = flatDevice,
          CockpitWheel = (cockpitWheel.SelectedItem as Option)?.Id ?? CockpitWheels.Game, WheelRotation = (int)wheelRotation.Value,
          RemoveSteeringCorrections = steeringCorrections.Checked, RumbleStrength = rumbleStrength.Value,
          EngineRumble = engineRumble.Value, BrakeRumble = brakeRumble.Value };
    private string FieldOfViewCrop => (vrFieldOfViewCrop.SelectedItem as Option)?.Id ?? FieldOfView.All;

    private void RefreshCockpitWheel() => wheelRotation.Enabled = (cockpitWheel.SelectedItem as Option)?.Id is { } id && id != CockpitWheels.Game;

    private void RefreshForceFeedback()
    {
        foreach (var slider in new[] { ffbWeight, ffbStrength, ffbVibration }) slider.Enabled = ffbOverride.Checked;
    }

    // A car or track that is not installed (or before the catalog loads) stays chosen until replaced.
    private void SessionEdited()
    {
        if (applying) return;
        if (car.SelectedItem is CarItem c) chosenCar = c.Id;
        if (track.SelectedItem is TrackItem t) chosenTrack = t.Id;
        ShowTimeOfDay();
        ChoiceEdited();
    }

    private bool NightOnTrack => track.SelectedItem is TrackItem { Night: true };

    // Time of day shows the chosen time where the route has a night version, and Day where it has not.
    private void ShowTimeOfDay()
    {
        var was = applying; applying = true;
        try { timeOfDay.SelectedIndex = chosenTime == "night" && NightOnTrack ? 1 : 0; }
        finally { applying = was; }
    }

    internal void UseCatalog(ContentCatalog value)
    {
        catalog = value;
        applying = true;
        try
        {
            car.Items.Clear(); car.Items.AddRange([.. catalog.Cars]);
            track.Items.Clear(); track.Items.AddRange([.. catalog.Tracks]);
            SelectSession();
            seatCar.Items.Clear(); seatCar.Items.AddRange([.. catalog.Cars]);
            seatCar.SelectedItem = catalog.Cars.FirstOrDefault(c => c.Id == chosenCar) ?? catalog.Cars.FirstOrDefault();
        }
        finally { applying = false; }
        EnableActions();
    }

    private void SelectSession()
    {
        car.SelectedItem = catalog.Cars.FirstOrDefault(c => c.Id == chosenCar);
        track.SelectedItem = catalog.Tracks.FirstOrDefault(t => t.Id == chosenTrack);
        ShowTimeOfDay();
    }

    private void LoadCatalog()
    {
        if (string.Equals(catalogFolder, gameFolder, StringComparison.OrdinalIgnoreCase) && catalog.Cars.Count > 0) return;
        catalogFolder = gameFolder;
        try { UseCatalog(Installation.GameExists(gameFolder) ? RaceSession.Load(gameFolder!) : ContentCatalog.Empty); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            UseCatalog(ContentCatalog.Empty);
            notice.Text = "Could not read the installed cars and tracks. " + error.Message;
        }
    }

    // Why Launch VR cannot start the chosen Practice / Race event, if it cannot.
    private string? SessionProblem()
    {
        var choices = Current;
        if (choices.LaunchMode == "Normal") return null;
        if (catalog.Cars.Count == 0 || catalog.Tracks.Count == 0) return "No installed cars or tracks were found for Practice or Race.";
        if (!catalog.Cars.Any(c => c.Id == choices.Car)) return $"Choose a car: {choices.Car} is not installed.";
        if (!catalog.Tracks.Any(t => t.Id == choices.Track)) return $"Choose a track: {choices.Track} is not installed.";
        return null;
    }

    private void LoadChoices()
    {
        try { saved = LauncherSettings.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            saved = new();
            notice.Text = "Could not read the launcher settings; defaults are shown. " + error.Message;
        }
        ApplyChoices(saved);
        hudFileSeen = HudFileWritten();
    }

    private void ShowHudPlacement(HudPlacement hud)
    {
        hudDistance.Value = hud.Distance; hudSize.Value = hud.Size; hudUp.Value = hud.Up; hudRight.Value = hud.Right;
    }

    private static DateTime HudFileWritten()
    {
        try { return File.GetLastWriteTimeUtc(HudPlacementFile.FilePath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return default; }
    }

    // The seat panel's HUD page saved a new placement during a VR session: show it, unless the HUD
    // sliders have unsaved changes.
    private void ReloadHudPlacement()
    {
        var written = HudFileWritten();
        if (written == hudFileSeen) return;
        hudFileSeen = written;
        if (HudPlacementFile.Read() is not { } hud || hud == saved.Hud || Current.Hud != saved.Hud) return;
        var edited = Current != saved;
        saved = saved.WithHud(hud);
        ShowHudPlacement(hud);
        if (!edited) notice.Text = "HUD placement from the cockpit loaded.";
    }

    private void ApplyChoices(Choices choices)
    {
        hudFollow.Checked = choices.HudFollowView;
        hudShow.Checked = choices.HudShow; hudDial.Checked = choices.HudDial; hudMinimap.Checked = choices.HudMinimap;
        hudCounters.Checked = choices.HudCounters; hudPositions.Checked = choices.HudPositions; ShowHudPlacement(choices.Hud);
        screenDistance.Value = choices.ScreenDistance; intro3d.Checked = choices.Intro3D; skipIntro.Checked = choices.SkipIntro;
        diagnosticLogging.Checked = choices.DiagnosticLogging; performanceDisplay.Checked = choices.PerformanceDisplay;
        classicColor.Checked = choices.ClassicColor;
        cockpitLight.SelectedIndex = Math.Max(0, Array.IndexOf(CockpitLights.Ids, choices.CockpitLight));
        ShowDifficulty(choices);
        ShowDesktopGraphics(choices);
        textureFiltering.SelectedIndex = Math.Max(0, Array.IndexOf(TextureFilters.Ids, choices.TextureFiltering));
        if (choices.ValidForceFeedback)
        {
            ffbStrength.Value = choices.ForceFeedbackStrength; ffbWeight.Value = choices.ForceFeedbackWeight; ffbVibration.Value = choices.ForceFeedbackVibration;
        }
        ffbOverride.Checked = choices.ForceFeedbackOverride; RefreshForceFeedback();
        cockpitWheel.SelectedIndex = Math.Max(0, Array.IndexOf(CockpitWheels.Ids, choices.CockpitWheel));
        if (CockpitWheels.ValidRotation(choices.WheelRotation)) wheelRotation.Value = choices.WheelRotation;
        steeringCorrections.Checked = choices.RemoveSteeringCorrections;
        if (Choices.ValidRumble(choices.RumbleStrength)) rumbleStrength.Value = choices.RumbleStrength;
        if (Choices.ValidEffect(choices.EngineRumble)) engineRumble.Value = choices.EngineRumble;
        if (Choices.ValidEffect(choices.BrakeRumble)) brakeRumble.Value = choices.BrakeRumble;
        RefreshCockpitWheel();
        newCockpitTextures.Checked = choices.NewCockpitTextures;
        runtime.SelectedItem = OpenXrRuntimes.Valid(choices.Runtime) ? choices.Runtime : OpenXrRuntimes.Default; UpdateRuntimeStatus();
        seatKeys = SeatKeys.TryParse(choices.SeatKeys, out var keys) ? keys : SeatKeys.Parse(SeatKeys.Default); UpdateSeatKeys();
        ShowPanelControls(choices);
        modernInterface.Checked = choices.ModernInterface;
        renderScale.Value = choices.VrRenderScale;
        vrFieldOfViewCrop.SelectedIndex = Math.Max(0, Array.IndexOf(FieldOfView.Crops, choices.VrFieldOfViewCrop));
        vrFieldOfView.Value = choices.VrFieldOfView;
        recenterKey = choices.RecenterKey; recenterModifiers = choices.RecenterModifiers; UpdateRecenterLabel();
        recenterDevice = choices.RecenterDevice; UpdateDeviceRecenter();
        flatKey = choices.FlatKey; flatModifiers = choices.FlatModifiers; UpdateFlatLabel();
        flatDevice = choices.FlatDevice; UpdateDeviceFlat();
        keepHorizonLevel.Checked = choices.KeepHorizonLevel;
        applying = true;
        try
        {
            launchMode.SelectedItem = launchMode.Items.Cast<Option>().First(o => o.Id == choices.LaunchMode);
            opponentCars.SelectedItem = opponentCars.Items.Cast<Option>().First(o => o.Id == choices.OpponentCars);
            laps.Value = choices.Laps; opponents.Value = choices.Opponents; vrCockpit.Checked = choices.VrCockpit;
            chosenCar = choices.Car; chosenTrack = choices.Track; chosenTime = choices.TimeOfDay;
            SelectSession();
        }
        finally { applying = false; }
        LauncherAppearance.Modern = choices.ModernInterface;
        graphicsUndo = null;
        ShowGraphics(choices.GraphicsQuality, choices.VrMsaa, choices.VrRenderScale);
        EnableActions();
    }

    private void ChoiceEdited()
    {
        const string unsaved = "Unsaved changes. Save settings or launch to keep them.";
        if (Current != saved) notice.Text = unsaved;
        else if (notice.Text == unsaved) notice.Text = ""; // several choices applied one by one match again
        EnableActions();
    }

    private bool SaveChoices(bool announce)
    {
        try
        {
            LauncherSettings.Save(Current);
            saved = Current;
            hudFileSeen = HudFileWritten();
            if (announce) notice.Text = "Settings saved for the next launch.";
            EnableActions();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            notice.Text = "Could not save the launcher settings. " + error.Message;
            return false;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        RestoreWindow();
        base.OnLoad(e);
    }

    private void RestoreWindow()
    {
        window = LauncherSettings.LoadWindow();
        var work = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(LauncherAppearance.Px(this, 560), work.Width), Math.Min(LauncherAppearance.Px(this, 540), work.Height));
        var available = new Size(work.Width - (Width - ClientSize.Width), work.Height - (Height - ClientSize.Height));
        ClientSize = window.ClientSizeAtDpi(DeviceDpi, available);
        if (StartPosition != FormStartPosition.Manual) Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
        var collapsed = window.CollapsedSections;
        var advanced = UseAdvancedView(window);
        window = LauncherWindow.FromClientSize(ClientSize, DeviceDpi) with { Maximized = window.Maximized, AdvancedView = advanced, CollapsedSections = collapsed };
        viewPicker.Advanced = advanced;
        ApplyCollapsedSections(collapsed);
        if (window.Maximized) WindowState = FormWindowState.Maximized;
        windowLoaded = true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (testing && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            notice.Text = "Waiting for the OpenXR check to finish before closing.";
            return;
        }
        if (windowLoaded)
        {
            var maximized = WindowState == FormWindowState.Maximized;
            var size = maximized || WindowState == FormWindowState.Minimized ? RestoreBounds.Size - (Size - ClientSize) : ClientSize;
            window = LauncherWindow.FromClientSize(size, DeviceDpi) with { Maximized = maximized, AdvancedView = window.AdvancedView, CollapsedSections = window.CollapsedSections };
            try { LauncherSettings.SaveWindow(window); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        base.OnFormClosing(e);
    }

    internal void ApplyCollapsedSections(string? collapsedTitles)
    {
        var collapsed = (window with { CollapsedSections = collapsedTitles }).Collapsed();
        foreach (var header in sectionHeaders) header.Collapsed = collapsed.Contains(header.Title);
    }

    private void EnableActions()
    {
        gamePath.Text = gameFolder ?? "";
        var idle = !testing && !supervising && !recovering && !capturingRecenter && !capturingFlat;
        var valid = Installation.GameExists(gameFolder);
        var pending = Installation.SessionPending(gameFolder);
        var playLease = valid && File.Exists(Path.Combine(gameFolder!, Installation.PlayLease));
        // Launch with Practice / Race stages the session as Launch VR does, without the headset check.
        var desktopProblem = Current.LaunchMode == "Normal" ? null : Installation.VrLaunchProblem(gameFolder, probePath, rendererPath, desktop: true) ?? SessionProblem();
        desktop.Enabled = idle && valid && recoveryError is null && !pending && desktopProblem is null;
        profiles.SetIdle(idle && !pending);
        desktop.AccessibleDescription = desktopProblem ?? (Current.LaunchMode == "Normal" ? "Start the unmodified game on the desktop." : $"Start the {Current.LaunchMode} session on the desktop.");
        var problem = recoveryError ?? Installation.VrLaunchProblem(gameFolder, probePath, rendererPath) ?? SessionProblem();
        vr.Enabled = idle && problem is null;
        vr.AccessibleDescription = problem ?? "Start GRID Autosport in VR through Steam.";
        save.Enabled = idle && Current != saved;
        recover.Enabled = idle && playLease;
        end.Visible = supervising;
        end.Enabled = supervising && !ending;
        browse.Enabled = idle;
        query.Enabled = pattern.Enabled = refreshHeadset.Enabled = idle && File.Exists(probePath);
        defaults.Enabled = idle;
        var mode = (launchMode.SelectedItem as Option)?.Id ?? "Normal";
        launchMode.Enabled = idle;
        car.Enabled = track.Enabled = laps.Enabled = idle && mode != "Normal" && catalog.Cars.Count > 0;
        timeOfDay.Enabled = track.Enabled && NightOnTrack;
        vrCockpit.Enabled = idle && mode != "Normal";
        hudParts.Enabled = hudShow.Checked;
        drivingBindings.Enabled = !supervising && !recovering;
        opponents.Enabled = opponentCars.Enabled = idle && mode == "Race" && catalog.Cars.Count > 0;
        sessionSummary.Text = RaceSession.Summary(Current, catalog) + (mode == "Race" && opponentCars.SelectedItem is Option { Id: "class" } && car.SelectedItem is CarItem c
            ? $" Discipline: {c.Class}{(catalog.Cars.Any(o => o.Id != c.Id && o.Class == c.Class && c.Class != "Other") ? "" : "; no other installed car shares it, so opponents use your car")}." : "");
        recenter.Enabled = !testing && !supervising && !recovering;
        bindRecenterDevice.Enabled = !testing && !supervising && !recovering && !capturingRecenter && !capturingFlat;
        clearRecenterDevice.Enabled = bindRecenterDevice.Enabled && recenterDevice is not null;
        flatKeyButton.Enabled = recenter.Enabled;
        bindFlatDevice.Enabled = bindRecenterDevice.Enabled;
        clearFlatDevice.Enabled = bindFlatDevice.Enabled && flatDevice is not null;
        runtime.Enabled = !testing && !supervising && !recovering;
        foreach (var button in seatKeyButtons) button.Enabled = !testing && !supervising && !recovering;
        defaultSeatKeys.Enabled = !testing && !supervising && !recovering;
        EnablePanelControls(!testing && !supervising && !recovering);
        seatCar.Enabled = seatRight.Enabled = seatForward.Enabled = seatUp.Enabled = resetSeat.Enabled = resetAllSeats.Enabled =
            !testing && !supervising && !recovering && catalog.Cars.Count > 0;
        installCockpitTextures.Enabled = installCockpitFile.Enabled = idle && !cockpitTextureBusy && !cockpitTexturesInstalled;
        removeCockpitTextures.Enabled = idle && !cockpitTextureBusy && cockpitTexturesInstalled;
        EnableGraphicsEditors(!testing && !supervising && !recovering);
        UpdateSimpleContext();
        state.Text = supervising && desktopSession ? (launchStatus is { Stage: not VrLaunchStatus.Running } preparing ? preparing.Message
                : $"{Current.LaunchMode} in progress on the desktop. Pause in the game to restart or quit, or choose End session; the launcher then restores the original game files.")
            : supervising ? (launchStatus is { Stage: not VrLaunchStatus.Running } starting ? starting.Message
                : (launchStatus is null ? "" : "VR active · " + (Current.Runtime == OpenXrRuntimes.Default ? OpenXrRuntimes.DefaultLabel : Current.Runtime) + ". ") +
                    (Current.LaunchMode == "Normal"
                    ? "VR session in progress. Quit the game normally, or choose End session; the launcher then restores the original game files."
                    : $"{Current.LaunchMode} in progress. Pause in the game to restart or quit, or choose End session; the launcher then restores the original game files."))
            : recoveryError is not null ? "Restore original files needs attention: " + recoveryError
            : playLease ? "A VR session is active or was interrupted. After the game exits, choose Restore original files."
            : pending ? "A VR benchmark session is pending. Restore it with bridge/run.py --restore before launching."
            : !valid ? (gameFolder is null ? "Choose your GRID Autosport Steam folder in Settings → Paths and runtime." : Installation.FolderProblem(gameFolder))
            : problem is not null ? problem
            : Installation.UntestedNotice(gameFolder) is { } untested ? untested + " Connect your headset, then choose Launch VR."
            : "Ready. Connect your headset, then choose Launch VR.";
    }

    private void RefreshInstallation()
    {
        recoveryError = null;
        LoadCatalog();
        var recovered = false;
        if (Installation.GameExists(gameFolder))
        {
            try { recovered = VrPlaySession.Recover(gameFolder); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { recoveryError = error.Message; }
        }
        EnableActions();
        if (recovered) notice.Text = "Restored the game files from the interrupted VR session.";
    }

    private void ChooseGame()
    {
        using var dialog = new FolderBrowserDialog { Description = "Select your GRID Autosport folder.", ShowNewFolderButton = false, UseDescriptionForTitle = true };
        if (gameFolder is not null) dialog.InitialDirectory = gameFolder;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!Installation.GameExists(dialog.SelectedPath))
        {
            notice.Text = Installation.FolderProblem(dialog.SelectedPath);
            return;
        }
        cleanupLifetime?.Cancel();
        gameFolder = dialog.SelectedPath;
        notice.Text = Installation.UntestedNotice(gameFolder) ?? "Game folder selected.";
        RefreshInstallation();
    }

    // Bound wheels must be the connected ones (DrivingControls.ResolveDevices): a wheel Windows
    // re-registered keeps its bindings and its recenter button; a missing one, or one that now
    // reports another product, is named before the game starts without it.
    private bool CheckDrivingDevices()
    {
        DrivingControls controls;
        try { controls = DrivingControls.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; } // The session reports it.
        static bool Direct(DrivingBinding b) => !b.Keyboard && b.DeviceType != "xinput_pad";
        var bound = controls.Enabled && controls.Bindings.Any(Direct);
        if (!bound && !(recenterDevice is { } saved && Direct(saved)) && !(flatDevice is { } savedFlat && Direct(savedFlat))) return true;
        List<(string Id, string Product, string Name)> connected;
        try { using var input = new DrivingInput(Handle); connected = input.Devices.Where(d => !d.Xbox).Select(d => (d.Id, d.Product, d.Name)).ToList(); }
        catch (Exception error) when (error is IOException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return true; }
        List<string> moved = [], missing = [];
        if (bound)
        {
            (moved, missing) = controls.ResolveDevices(connected);
            if (moved.Count != 0)
                try { controls.Save(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Driving controls: " + error.Message; return false; }
        }
        if (recenterDevice is { } recenterButton && Direct(recenterButton))
        {
            var single = new DrivingControls { Bindings = [recenterButton] };
            if (single.ResolveDevices(connected).Retargeted.Count != 0) { recenterDevice = single.Bindings[0]; UpdateDeviceRecenter(); moved.Add(recenterDevice.Device + " (recenter button)"); }
        }
        if (flatDevice is { } flatButton && Direct(flatButton))
        {
            var single = new DrivingControls { Bindings = [flatButton] };
            if (single.ResolveDevices(connected).Retargeted.Count != 0) { flatDevice = single.Bindings[0]; UpdateDeviceFlat(); moved.Add(flatDevice.Device + " (flat screen button)"); }
        }
        if (moved.Count != 0)
            notice.Text = "Driving controls now use " + string.Join(", ", moved.Distinct()) + ": Windows re-registered it since your bindings were made.";
        if (missing.Count == 0) return true;
        var answer = MessageBox.Show(this, "These controllers from Driving controls are not connected: " + string.Join(", ", missing.Distinct()) + "." + Environment.NewLine + Environment.NewLine +
            "Their bindings will not work in this session. A wheel switched to another compatibility mode counts as another controller: switch it back, or bind it again in Driving controls." +
            Environment.NewLine + Environment.NewLine + "Connect them and launch again, or launch anyway?", "Driving controls",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer == DialogResult.Yes) return true;
        notice.Text = "Launch cancelled. Connect the controller, then launch again.";
        return false;
    }

    // desktop: Launch with Practice / Race, the same session on the desktop without the headset.
    private async Task RunVrAsync(bool desktop = false)
    {
        if (supervising || testing || gameFolder is null || !CheckDrivingDevices() || !SaveChoices(false)) return;
        using var pause = new DataCleanup.Pause();
        if (!desktop && Current.NewCockpitTextures && CockpitTexturePack.Current is not null && !await EnsureCockpitTexturesAsync()) return;
        supervising = true;
        desktopSession = desktop;
        launchStatus = null;
        launchProgress?.Dispose();
        launchProgress = new LaunchProgressForm();
        launchProgress.Show(this);
        launchProgress.DisplayProgress(new(desktop ? "Preparing the game files…" : "Checking the headset…"));
        EnableActions();
        try
        {
            notice.Text = desktop
                ? (Current.LaunchMode == "Normal" ? "The game starts on the desktop with your career profile. Exit the game as usual: the launcher then restores the original game files."
                    : RaceSession.Summary(Current, catalog) + " The game starts on the desktop. Finish with Quit in the game's pause menu: the launcher then restores the original game files.")
                : (Current.LaunchMode == "Normal" ? "" : RaceSession.Summary(Current, catalog) + " ") +
                  $"Checking the headset, then Steam opens the game. Put on your headset. Press {RecenterShortcut.Label(recenterKey, recenterModifiers)} in the game to recenter" +
                  (flatKey == 0 ? "." : $", {FlatScreen.Label(flatKey, flatModifiers)} for the flat screen and back.");
            // An OpenXR add-on layer may block the headset check: name it, and with the player's
            // agreement launch again with it disabled for GRID Autosport VR only (VrApiLayers.cs).
            List<VrLayerBypass> approved = [], remember = [];
            for (var attempt = 0; ; ++attempt)
            {
                using var worker = Process.Start(desktop ? Installation.DesktopSessionStartInfo(gameFolder) : Installation.VrStartInfo(gameFolder, approved, remember))
                    ?? throw new IOException("The session supervisor did not start.");
                launchSupervisor = (worker.Id, worker.StartTime.ToUniversalTime()); launchStatus = null;
                launchTimer.Start();
                var errors = worker.StandardError.ReadToEndAsync();
                await worker.WaitForExitAsync();
                var detail = (await errors).Trim();
                if (IsDisposed) return;
                launchTimer.Stop(); PollLaunchStatus(); launchSupervisor = null;
                if (worker.ExitCode == VrLayerBlockedException.ExitCode && attempt < 4 && VrApiLayers.ReadRecovery() is { } recovery)
                {
                    notice.Text = "Review the VR compatibility prompt to continue…";
                    launchProgress?.DisplayProgress(new("Review the VR compatibility prompt to continue…"));
                    var choice = VrLayerRecoveryForm.Confirm(this, recovery);
                    if (IsDisposed) return;
                    if (!choice.Retry) { notice.Text = "VR launch cancelled. No OpenXR layer was disabled."; launchProgress?.Close(); break; }
                    approved.AddRange(recovery.Layers);
                    if (choice.Remember) remember.AddRange(recovery.Layers);
                    notice.Text = "Checking the headset again with " + string.Join(", ", recovery.Layers.Select(layer => layer.DisplayName)) + " disabled for GRID Autosport VR…";
                    launchProgress?.DisplayProgress(new(notice.Text));
                    continue;
                }
                notice.Text = worker.ExitCode == 0 ? (desktop ? "Session ended. Original game files restored." : "VR session ended. Original game files restored.")
                    : approved.Count > 0 && worker.ExitCode == VrLayerBlockedException.ExitCode ? $"VR still could not start after disabling {string.Join(", ", approved.Select(layer => layer.DisplayName))}. {detail}"
                    : detail.Length > 0 ? detail : (desktop ? "The session" : "VR session") + " exited with code " + worker.ExitCode + ".";
                if (worker.ExitCode == 0 || launchStatus?.Stage == VrLaunchStatus.Running) launchProgress?.Close();
                else launchProgress?.DisplayProgress(new(notice.Text, Failed: true));
                UpdateLayerBypassSummary();
                break;
            }
        }
        catch (Exception error) { if (!IsDisposed) { notice.Text = error.Message; launchProgress?.DisplayProgress(new(error.Message, Failed: true)); } }
        finally
        {
            launchTimer.Stop(); launchSupervisor = null; launchStatus = null;
            supervising = false; desktopSession = false;
            if (!IsDisposed) { UpdateLastPerformance(); RefreshInstallation(); }
        }
    }

    // The running supervisor's step: progress window and status line.
    private void PollLaunchStatus()
    {
        if (launchSupervisor is not { } supervisor || VrLaunchStatus.Read(supervisor.Id, supervisor.StartedUtc) is not { } status || status == launchStatus) return;
        launchStatus = status;
        launchProgress?.DisplayProgress(status.Stage switch
        {
            VrLaunchStatus.Running => new(status.Message, Finished: true),
            VrLaunchStatus.Failed => new(status.Message, Failed: true),
            _ => new(status.Message),
        });
        if (status.Stage == VrLaunchStatus.Failed) notice.Text = status.Message;
        EnableActions();
    }

    // Downloads and installs the pack if it is missing. False when it is not installed afterwards.
    private async Task<bool> EnsureCockpitTexturesAsync(string? localZip = null)
    {
        if (CockpitTexturePack.Current is not { } pack || cockpitTextureBusy) return false;
        cockpitTextureBusy = true; EnableActions();
        try
        {
            cockpitTextureStatus.Text = "Checking the installed cockpit textures…";
            if (await Task.Run(() => CockpitTexturePack.Installed(pack))) return cockpitTexturesInstalled = true;
            using var dialog = new CockpitTextureForm(pack, localZip);
            var result = dialog.ShowDialog(this);
            cockpitTexturesInstalled = await Task.Run(() => CockpitTexturePack.Installed(pack));
            if (!IsDisposed && !cockpitTexturesInstalled)
                notice.Text = result == DialogResult.Cancel ? "Cockpit texture download cancelled. Launch again to retry, or untick Use redrawn cockpit textures to launch with the originals."
                    : "Cockpit textures: " + (dialog.Failure?.Message ?? "not installed.") + " Untick Use redrawn cockpit textures to launch with the originals.";
            else if (!IsDisposed) notice.Text = "Cockpit textures installed.";
            return cockpitTexturesInstalled;
        }
        finally
        {
            cockpitTextureBusy = false;
            if (!IsDisposed) { UpdateCockpitTextureStatus(); EnableActions(); }
        }
    }

    private async Task RemoveCockpitTexturesAsync()
    {
        if (CockpitTexturePack.Current is not { } pack || cockpitTextureBusy) return;
        cockpitTextureBusy = true; EnableActions();
        try
        {
            await Task.Run(() => CockpitTexturePack.Remove(pack));
            notice.Text = "Cockpit textures removed. VR launches use the original textures" + (newCockpitTextures.Checked ? " until they are downloaded again." : ".");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Cockpit textures: " + error.Message; }
        finally
        {
            cockpitTexturesInstalled = await Task.Run(() => CockpitTexturePack.Installed(pack));
            cockpitTextureBusy = false;
            if (!IsDisposed) { UpdateCockpitTextureStatus(); EnableActions(); }
        }
    }

    // Reads whether the pack is installed (hashing it) off the UI thread at startup.
    private async Task RefreshCockpitTexturesAsync()
    {
        if (CockpitTexturePack.Current is not { } pack) return;
        cockpitTextureStatus.Text = "Checking the installed cockpit textures…";
        cockpitTexturesInstalled = await Task.Run(() => CockpitTexturePack.Installed(pack));
        if (!IsDisposed) { UpdateCockpitTextureStatus(); EnableActions(); }
    }

    private void UpdateCockpitTextureStatus()
    {
        if (CockpitTexturePack.Current is not { } pack) return;
        cockpitTextureStatus.Text = cockpitTexturesInstalled ? $"Pack {pack.Version} installed ({pack.InstalledBytes / 1_000_000:0} MB)."
            : $"Pack {pack.Version} not installed: a {pack.SizeLabel} download.";
    }

    private async Task EndSessionAsync()
    {
        if (!supervising || ending || gameFolder is null) return;
        ending = true;
        EnableActions();
        try
        {
            notice.Text = "Closing GRID Autosport…";
            var folder = gameFolder;
            var closed = await Task.Run(() => VrPlaySession.EndSession(folder, TimeSpan.FromSeconds(15)));
            if (!IsDisposed && supervising)
                notice.Text = closed ? "GRID Autosport closed. Restoring the original game files…" : "GRID Autosport is not running yet; the session ends when Steam's start times out.";
        }
        catch (Exception error) { if (!IsDisposed) notice.Text = error.Message; }
        finally
        {
            ending = false;
            if (!IsDisposed) EnableActions();
        }
    }

    // The game rewrites its graphics settings when it exits, so they are set only while it is closed.
    private bool DesktopGameIdle()
    {
        try { VrPlaySession.EnsureIdle(); return true; }
        catch (IOException error) { notice.Text = error.Message; return false; }
    }

    private static bool ProfileSelected()
    {
        try { return ProfileService.Open().SelectedId() != ProfileStore.CurrentCareer; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { return true; }
    }

    private void RunDesktop()
    {
        if (!SaveChoices(false)) return;
        using var pause = new DataCleanup.Pause();
        try
        {
            Process.Start(Installation.DesktopStartInfo(gameFolder))?.Dispose();
            notice.Text = "Launch request sent to Steam.";
        }
        catch (Exception error) { notice.Text = error.Message; }
        EnableActions();
    }

    private async Task RecoverAsync()
    {
        if (gameFolder is null) return;
        using var pause = new DataCleanup.Pause();
        recovering = true;
        EnableActions();
        try
        {
            var folder = gameFolder;
            var restored = await Task.Run(() => VrPlaySession.Recover(folder));
            recoveryError = null;
            notice.Text = restored ? "Original game files restored." : "No VR session needed restoring.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            recoveryError = error.Message;
            notice.Text = error.Message;
        }
        finally
        {
            recovering = false;
            EnableActions();
        }
    }

    private void OpenLogs(string? folder = null)
    {
        try
        {
            folder ??= Installation.LatestLogs();
            ProfileStore.NoLinks(folder);
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) { notice.Text = error.Message; }
    }

    private async Task RunProbeAsync(bool stereo)
    {
        if (testing) return;
        testing = true;
        EnableActions();
        try
        {
            Directory.CreateDirectory(Installation.LogDirectory);
            var logFile = Path.Combine(Installation.LogDirectory, (stereo ? "eye-test-" : "openxr-") + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".log");
            notice.Text = stereo ? "Running the headset eye test…" : "Checking the 32-bit OpenXR runtime…";
            // Remembered OpenXR layer bypasses apply; new ones need the Launch VR prompt.
            var catalog = await Task.Run(VrApiLayers.Catalog);
            var layers = VrApiLayers.Select(VrApiLayers.Remembered(), catalog);
            using var worker = Process.Start(Installation.ProbeStartInfo(probePath, stereo, logFile, Current.Runtime, layers)) ?? throw new IOException("The OpenXR probe did not start.");
            await worker.WaitForExitAsync();
            var failure = Installation.ProbeError(worker.ExitCode);
            if (failure is not null && File.Exists(logFile) && VrApiLayers.Failures(await File.ReadAllTextAsync(logFile)) is { Count: > 0 } blocked)
                failure = VrApiLayers.Describe(blocked) + (VrApiLayers.Recovery(await File.ReadAllTextAsync(logFile), catalog, layers) is not null
                    ? " Launch VR offers to disable it for GRID Autosport VR only." : " No supported automatic layer bypass is available; disable or repair that OpenXR add-on.");
            if (failure is null && File.Exists(logFile) && HeadsetResolution.FromProbeLog(File.ReadLines(logFile)) is { } headset)
            {
                headsetResolution = headset;
                try { headset.Save(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                UpdateVrSummary();
            }
            notice.Text = (failure ?? (stereo ? "The probe showed its test pattern." : "Runtime check passed; headset resolution refreshed.")) +
                (File.Exists(logFile) ? Environment.NewLine + logFile : " The probe did not create its log.");
        }
        catch (Exception error) { notice.Text = error.Message; }
        finally
        {
            testing = false;
            EnableActions();
        }
    }

    private void UpdateLayerBypassSummary()
    {
        var count = VrApiLayers.Remembered().Count;
        layerBypassSummary.Text = count switch { 0 => "No remembered OpenXR layer bypasses.", 1 => "1 remembered OpenXR layer bypass.", _ => $"{count} remembered OpenXR layer bypasses." };
    }

    private void UpdateRuntimeStatus()
    {
        var choice = runtime.SelectedItem as string ?? OpenXrRuntimes.Default;
        runtimeStatus.Text = OpenXrRuntimes.Describe(choice);
    }

    private void UpdateDeviceRecenter()
    {
        deviceRecenterHint.Text = recenterDevice is null ? "No controller / wheel button." : DrivingInput.Description(recenterDevice);
        clearRecenterDevice.Enabled = bindRecenterDevice.Enabled && recenterDevice is not null;
    }

    private void UpdateDeviceFlat()
    {
        deviceFlatHint.Text = flatDevice is null ? "No controller / wheel button." : DrivingInput.Description(flatDevice);
        clearFlatDevice.Enabled = bindFlatDevice.Enabled && flatDevice is not null;
    }

    private void UpdateFlatLabel()
    {
        flatKeyButton.Text = FlatScreen.Label(flatKey, flatModifiers);
        flatHint.Text = flatKey == 0
            ? "No key: a controller or wheel button can still switch to the flat screen."
            : $"Press {flatKeyButton.Text} in GRID Autosport to put the race on the flat screen in front of you, for a view that looks wrong or uncomfortable in VR; press it again to go back. Menus and loading screens use that screen anyway.";
    }

    private void UpdateRecenterLabel()
    {
        recenter.Text = RecenterShortcut.Label(recenterKey, recenterModifiers);
        recenterHint.Text = $"Press {recenter.Text} in GRID Autosport to recenter: sit comfortably and face forward. It also places the screen used for loading and menus in front of you.";
    }

    // Key capture as in GRID2VR: the next key press (with Ctrl, Alt, Shift) becomes the shortcut.
    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (capturingRecenter) return CaptureRecenterKey(keyData);
        if (capturingFlat) return CaptureFlatKey(keyData);
        if (capturingSeatKey >= 0) return CaptureSeatKey(keyData);
        if (keyData == Keys.F1) { ShowAbout(); return true; }
        return base.ProcessCmdKey(ref message, keyData);
    }
    // Self-tests build the form without network checks.
    internal static bool SelfTesting { get; set; }

    // The next key press becomes the seat key being changed: one key, no modifiers, not used by another.
    internal bool CaptureSeatKey(Keys keyData)
    {
        if (capturingSeatKey < 0) return false;
        var key = (int)(keyData & Keys.KeyCode);
        var index = capturingSeatKey;
        if (key == (int)Keys.Escape) { capturingSeatKey = -1; UpdateSeatKeys(); notice.Text = "Seat key unchanged."; return true; }
        if (key == (int)Keys.Back && index >= SeatKeys.Required)
        {
            seatKeys[index] = 0; capturingSeatKey = -1; UpdateSeatKeys(); ChoiceEdited();
            notice.Text = $"{SeatKeys.Actions[index]}: no key. Save settings or launch to keep it.";
            return true;
        }
        if (key is (int)Keys.ControlKey or (int)Keys.Menu or (int)Keys.ShiftKey) return true;
        if (!SeatKeys.ValidKey(key) || (keyData & (Keys.Control | Keys.Alt | Keys.Shift)) != 0) { notice.Text = "Choose another key: one key without Ctrl, Alt or Shift; Enter, Esc and Backspace are the panel's own."; return true; }
        var other = Array.IndexOf(seatKeys, key);
        if (other >= 0 && other != index) { notice.Text = $"{SeatKeys.Label(key)} is already {SeatKeys.Actions[other]}."; return true; }
        seatKeys[index] = key; capturingSeatKey = -1;
        UpdateSeatKeys(); ChoiceEdited();
        notice.Text = $"{SeatKeys.Actions[index]}: {SeatKeys.Label(key)}. Save settings or launch to keep it.";
        if (key == recenterKey && recenterModifiers == 0) notice.Text += " It is also the recenter key.";
        if (key == flatKey && flatModifiers == 0) notice.Text += " It is also the flat screen key.";
        return true;
    }

    private void UpdateSeatKeys()
    {
        for (var i = 0; i < seatKeyButtons.Length; ++i) seatKeyButtons[i].Text = SeatKeys.Label(seatKeys[i]);
    }

    internal bool CaptureRecenterKey(Keys keyData)
    {
        if (!capturingRecenter) return false;
        var key = (int)(keyData & Keys.KeyCode);
        if (key == (int)Keys.Escape) { capturingRecenter = false; UpdateRecenterLabel(); notice.Text = "Recenter shortcut unchanged."; EnableActions(); return true; }
        if (key is (int)Keys.ControlKey or (int)Keys.Menu or (int)Keys.ShiftKey or (int)Keys.LWin or (int)Keys.RWin) return true;
        var modifiers = ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Alt) != 0 ? 2 : 0) | ((keyData & Keys.Shift) != 0 ? 4 : 0);
        if (!RecenterShortcut.Valid(key, modifiers)) { notice.Text = "Choose another key; system shortcuts are reserved."; return true; }
        if (key == flatKey && modifiers == flatModifiers) { notice.Text = $"{RecenterShortcut.Label(key, modifiers)} is the flat screen key; choose another."; return true; }
        recenterKey = key; recenterModifiers = modifiers; capturingRecenter = false;
        UpdateRecenterLabel(); ChoiceEdited();
        notice.Text = "Recenter shortcut changed. Save settings or launch to keep it.";
        return true;
    }

    // The flat screen key, as the recenter key; Backspace (alone) leaves it without a key.
    internal bool CaptureFlatKey(Keys keyData)
    {
        if (!capturingFlat) return false;
        var key = (int)(keyData & Keys.KeyCode);
        if (key == (int)Keys.Escape) { capturingFlat = false; UpdateFlatLabel(); notice.Text = "Flat screen key unchanged."; EnableActions(); return true; }
        if (key is (int)Keys.ControlKey or (int)Keys.Menu or (int)Keys.ShiftKey or (int)Keys.LWin or (int)Keys.RWin) return true;
        var modifiers = ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Alt) != 0 ? 2 : 0) | ((keyData & Keys.Shift) != 0 ? 4 : 0);
        if (key == (int)Keys.Back && modifiers == 0)
        {
            flatKey = flatModifiers = 0; capturingFlat = false;
            UpdateFlatLabel(); ChoiceEdited();
            notice.Text = "Flat screen: no key. Save settings or launch to keep it.";
            return true;
        }
        if (!RecenterShortcut.Valid(key, modifiers)) { notice.Text = "Choose another key; system shortcuts are reserved."; return true; }
        if (key == recenterKey && modifiers == recenterModifiers) { notice.Text = $"{RecenterShortcut.Label(key, modifiers)} is the recenter key; choose another."; return true; }
        flatKey = key; flatModifiers = modifiers; capturingFlat = false;
        UpdateFlatLabel(); ChoiceEdited();
        notice.Text = "Flat screen key changed. Save settings or launch to keep it.";
        return true;
    }

    internal void UpdateDrivingSummary()
    {
        try
        {
            var controls = DrivingControls.Load();
            var devices = controls.Bindings.Select(b => b.Device).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            drivingSummary.Text = controls.Bindings.Count == 0 ? "None: the game's own controls are used."
                : $"{(controls.Enabled ? "On" : "Off")}: {controls.Bindings.Count} {(controls.Bindings.Count == 1 ? "binding" : "bindings")} on {string.Join(", ", devices)}.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { drivingSummary.Text = "Could not read the driving controls: " + error.Message; }
    }

    internal void UpdateVrSummary() => vrSummary.Text = headsetResolution?.Summary(renderScale.Value,
        FieldOfViewCrop == FieldOfView.Vertical ? 100 : vrFieldOfView.Value, vrFieldOfView.Value) ??
        "Connect your headset and choose Refresh headset to see the render size. VR launches read it automatically.";

    internal void UseHeadset(HeadsetResolution? value) { headsetResolution = value; UpdateVrSummary(); }

    private void ShowAbout()
    {
        using var about = new AboutForm(gameFolder, !supervising && !recovering && !testing);
        about.ShowDialog(this);
    }

    // At startup (Help / About → Check for updates at startup): a quiet check that only reports a
    // newer release. Failures, including the release list not being public, are not shown.
    private async Task CheckUpdatesAtStartup()
    {
        try
        {
            var prefs = UpdatePreferences.Load();
            if (!prefs.CheckAtStartup) return;
            using var http = Updates.CreateClient();
            var release = await new Updates(http).Check(prefs.Experimental, CancellationToken.None);
            if (release is not null && !IsDisposed && !supervising)
                notice.Text = $"Update available: {release.Tag}. Open Help / About (? or F1) to download and install it.";
        }
        catch (Exception error) when (error is IOException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException or TaskCanceledException
                                          or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException) { }
    }

    private void ConfigureTooltips(Control help)
    {
        tips.SetToolTip(help, "Help / About. You can also press F1.");
        tips.SetToolTip(desktop, "Start the game on the desktop: the unmodified game for Normal, or the selected Practice or Race. Session files are removed when the game exits.");
        tips.SetToolTip(vr, "Check the headset, add the VR files and start the game through Steam. The files are removed when the game exits.");
        tips.SetToolTip(save, "Keep your launcher choices without launching.");
        tips.SetToolTip(recover, "Remove the VR files left by an interrupted session and restore the original game executable.");
        tips.SetToolTip(end, "Close this session's game (as its close button does) and restore the original game files. In Practice and Race, the game's pause menu also has Quit.");
        tips.SetToolTip(logs, "Open the latest session folder, or the headset logs if no session is available.");
        tips.SetToolTip(refreshHeadset, "Read the connected headset''s recommended resolution through the 32-bit OpenXR runtime.");
        tips.SetToolTip(launchMode, "Normal opens the game's menus. Practice starts the selected car and track on your own. Race adds computer-controlled opponents. Practice and Race apply to Launch VR and Launch.");
        tips.SetToolTip(car, "Your car for Practice or Race. The discipline after the name groups Same discipline opponents.");
        tips.SetToolTip(track, "The circuit or street route for Practice or Race.");
        tips.SetToolTip(launcherDifficulty, "Off (default): Practice and Race use the game's default difficulty. On: they start with the choices below. Normal launches keep your save profile's difficulty.");
        tips.SetToolTip(transmission, "The transmission for Practice and Race. H-pattern needs a shifter bound in Controls → Driving; with clutch needs Clutch bound.");
        tips.SetToolTip(aiDifficulty, "How fast the computer-controlled opponents are in Race.");
        tips.SetToolTip(flashbacks, "How many flashbacks you have in each session.");
        tips.SetToolTip(timeOfDay, "Practice and Race by day or at night. The game has night versions of most routes at Algarve, Austin, Brands Hatch, Hockenheim, Mont-Tremblant, Okutama, Sepang, Spa-Francorchamps and Yas Marina; other routes run by day.");
        tips.SetToolTip(laps, $"Laps for Practice or Race, 1–{RaceSession.MaxLaps}.");
        tips.SetToolTip(opponents, $"Race only: 1–{RaceSession.MaxOpponents} computer-controlled opponents. You start on pole.");
        tips.SetToolTip(vrCockpit, "Practice and Race in VR start in the driver's seat (the game's head camera) instead of the chase camera. The game's change-camera button still switches views. Normal races keep the camera you last used.");
        tips.SetToolTip(opponentCars, "Race only. Same car uses your car in its other liveries. Same discipline picks other installed cars of your car's discipline. Mixed picks any installed cars.");
        tips.SetToolTip(recenter, "Click, then press the key (with Ctrl, Alt or Shift) that recenters your view in VR.");
        tips.SetToolTip(flatKeyButton, "Click, then press the key (with Ctrl, Alt or Shift) that switches the race between VR and the flat screen; Backspace for no key.");
        tips.SetToolTip(bindFlatDevice, "Bind a controller or wheel button that switches the race between VR and the flat screen.");
        tips.SetToolTip(hudShow, "Show the race HUD in VR, even if the game's HUD options or difficulty settings turn it off. Off hides it. Applies to the next VR launch.");
        tips.SetToolTip(hudDial, "The rev dial with speed and gear.");
        tips.SetToolTip(hudMinimap, "The track map.");
        tips.SetToolTip(hudCounters, "The lap and time counters.");
        tips.SetToolTip(hudPositions, "Your race position and the gaps to the cars around you.");
        tips.SetToolTip(ffbOverride, ForceFeedbackHelp);
        tips.SetToolTip(cockpitWheel, CockpitWheelHelp);
        tips.SetToolTip(steeringCorrections, SteeringCorrectionsHelp);
        tips.SetToolTip(rumbleStrength, RumbleHelp);
        tips.SetToolTip(engineRumble, RumbleEffectsHelp);
        tips.SetToolTip(brakeRumble, RumbleEffectsHelp);
        tips.SetToolTip(wheelRotation, "Your wheel's rotation lock to lock, as set in its driver software (900° is common). Used by Hide driver and Follow.");
        tips.SetToolTip(textureFiltering, "How sharply the game's textures are filtered in VR. 16x anisotropic (default) keeps walls and the road sharp at steep angles; Steadier distance trades a little distant sharpness for less flicker in fine detail; Game keeps the game's own, mostly 4x.");
        tips.SetToolTip(cockpitLight, "Always (default): the inside of the car keeps a faint light in night races and its detail in shade and tunnels in day races, instead of turning pure black. At night: only in night races. Off: the game's own cockpit.");
        tips.SetToolTip(vrFieldOfView, "Lower values trim the edges of your VR view and render a proportionally smaller picture, which saves GPU time. 100% (default) keeps the headset's full view; objects keep their normal size. Below the suggested 50% the view gets very narrow. Applies to the next VR launch.");
        tips.SetToolTip(vrFieldOfViewCrop, "All edges trims the view evenly. Top and bottom keeps the full width, like looking out of a helmet visor. Applies when Field of view is below 100%.");
        tips.SetToolTip(classicColor, "On: the lighter, lower-contrast colors of version 0.2.0 and earlier. Off (default): the headset matches the game on a monitor.");
        tips.SetToolTip(diagnosticLogging, "On: the next VR launch saves extra troubleshooting detail in its session logs (a line a second while driving). Leave off for normal play.");
        tips.SetToolTip(performanceDisplay, "On: the next VR launch shows FPS (frames sent to the headset each second, against its refresh rate) and GPU usage (the graphics card's busiest engine, other applications included) in a small panel below your view. N/A means unavailable.");
        tips.SetToolTip(skipIntro, "On: the game's two startup logo videos are skipped when it starts in VR. Applies to the next VR launch.");
        tips.SetToolTip(intro3d, "On: the camera shots before a race starts are shown in 3D around you, without the game's 2D info panel and wipes. Off: they play on the screen ahead of you. Finish cameras and results always use the screen. Applies to the next VR launch.");
        tips.SetToolTip(screenDistance, "How far ahead of your seat the screen for videos, loading and menus appears, 1.5–6 m in 0.5 m steps. Default: 1.5 m. Applies to the next VR launch.");
        tips.SetToolTip(hudDistance, "How far ahead of your seat the HUD appears, 0.15–20 m in 0.05 m steps. Its apparent size stays the same. Default: 1 m. Applies to the next VR launch.");
        tips.SetToolTip(hudSize, "The HUD's apparent size, 10–200% in 5% steps. Default: 100%. Applies to the next VR launch.");
        tips.SetToolTip(hudUp, "Moves the HUD up or down from straight ahead, −100 to +60 cm. Default: 0. Applies to the next VR launch.");
        tips.SetToolTip(hudRight, "Moves the HUD left or right, −100 to +100 cm. Default: 0. Applies to the next VR launch.");
    }
    private static CheckBox HudPart(string name, string text) => new() { Name = name, AccessibleName = text, Text = text, Checked = true, AutoSize = true, Margin = new Padding(0, 0, 16, 4) };

    private static ComboBox Choice(string name) => new() { Name = name, DropDownStyle = ComboBoxStyle.DropDownList, Width = 320, MaxDropDownItems = 20 };
    private static NumericUpDown SeatValue(string name) => new()
    {
        Name = name, Minimum = -SeatOffset.Limit / 10m, Maximum = SeatOffset.Limit / 10m, DecimalPlaces = 1, Increment = .5m, Width = 80,
    };

    // Shows the chosen car's saved seat position.
    private void ShowSeat()
    {
        if (seatCar.SelectedItem is not CarItem chosen) { seatSummary.Text = "Choose your game folder to list its cars."; return; }
        SortedDictionary<string, SeatOffset> seats;
        try { seats = SeatAdjustments.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { seatSummary.Text = "Seat positions could not be read: " + error.Message; return; }
        var offset = seats.GetValueOrDefault(chosen.Id);
        applyingSeat = true;
        try { seatRight.Value = offset.Right / 10m; seatForward.Value = offset.Forward / 10m; seatUp.Value = offset.Up / 10m; }
        finally { applyingSeat = false; }
        var others = seats.Keys.Count(id => id != chosen.Id);
        seatSummary.Text = (offset.IsZero ? "The game's own position." : "Adjusted.") + (others > 0 ? $" {others} other car(s) adjusted." : "");
    }

    // Saves the chosen car's seat position as soon as a value changes.
    private void SeatEdited()
    {
        if (applyingSeat || seatCar.SelectedItem is not CarItem chosen) return;
        var offset = new SeatOffset((int)Math.Round(seatRight.Value * 10), (int)Math.Round(seatUp.Value * 10), (int)Math.Round(seatForward.Value * 10));
        try { SeatAdjustments.Set(chosen.Id, offset); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { notice.Text = "Seat: " + error.Message; }
        ShowSeat();
    }

    private static NumericUpDown Count(string name, int maximum) => new() { Name = name, Minimum = 1, Maximum = maximum, Value = 1, Width = 80 };
    private static Button Button(string text, string name) => new() { Text = text, Name = name, AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
    private static Label TextLabel(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 4, 0, 10) };
    private static VerticalStack Page(TabControl tabs, string title)
    {
        var page = new TabPage(title) { Padding = new Padding(16), AutoScroll = true, BackColor = SystemColors.Control };
        var content = new VerticalStack { Name = title + "Content" };
        page.Controls.Add(content); tabs.TabPages.Add(page);
        return content;
    }
    private static ResponsiveColumns Columns(Control parent)
    {
        var columns = new ResponsiveColumns(); parent.Controls.Add(columns); return columns;
    }
    private void Section(Control content, string title)
    {
        var header = new SectionHeader(title) { Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 12, 0, 8) };
        header.CollapsedChanged += (_, _) => window = window.WithCollapsed(sectionHeaders.Where(h => h.Collapsed).Select(h => h.Title).Distinct());
        sectionHeaders.Add(header); content.Controls.Add(header);
    }
    private static void Field(Control content, string title, Control control) => content.Controls.Add(new SettingRow(title, control));
}
