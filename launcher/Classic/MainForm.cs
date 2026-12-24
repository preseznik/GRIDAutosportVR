namespace GRIDAutosportVR;

// The Classic launcher window: GRID2VR's layout (header, status, tabs of collapsible sections, notice,
// footer) over LauncherController, which holds the launcher's state and starts everything.
internal sealed partial class MainForm : LauncherForm, ILauncherView
{
    private readonly LauncherController launcher;
    // The choices last shown (loaded or defaults): Current keeps those Classic has no control for.
    private Choices shown = new();
    private readonly SelectableStatusText state = new() { Name = "SessionStatus", AccessibleName = "Session status" },
        notice = new() { Name = "SessionNotice", AccessibleName = "Session message" };
    private readonly TextBox gamePath = new() { Name = "GameFolder", ReadOnly = true, Dock = DockStyle.Fill, AccessibleName = "Game folder" };
    private readonly Button browse = Button("Choose game folder…", "BrowseGame"), query = Button("Check runtime", "CheckRuntime"),
        pattern = Button("Show eye markers", "EyeMarkers"), defaults = Button("Restore defaults", "LauncherDefaults");
    private readonly CheckBox hudFollow = new() { Name = "HudFollowView", AccessibleName = "HUD follows view", AccessibleDescription = SettingHelp.HudFollowNotes, Text = "On", AutoSize = true };
    private readonly CheckBox hudShow = new() { Name = "HudShow", AccessibleName = "Show HUD", Text = "On", Checked = true, AutoSize = true },
        hudDial = HudPart("HudDial", "Dial"), hudMinimap = HudPart("HudMinimap", "Minimap"),
        hudCounters = HudPart("HudCounters", "Counters"), hudPositions = HudPart("HudPositions", "Position info");
    private readonly FlowLayoutPanel hudParts = new() { Name = "HudParts", AccessibleName = "HUD parts", AutoSize = true, WrapContents = true, Margin = Padding.Empty };
    private readonly DistanceSlider hudDistance = new("HudDistance", "HUD distance", Distances.HudMinimum, Distances.HudMaximum, 1m, Distances.HudSteps),
        screenDistance = new("ScreenDistance", "Screen distance", Distances.ScreenMinimum, Distances.ScreenMaximum, 1.5m, Distances.ScreenSteps);
    // Graphics -> VR HUD placement (HudPlacementFile.cs), shared with the seat panel's HUD page.
    private readonly ValueSlider hudSize = new("HudSize", HudPlacement.MinSize, HudPlacement.MaxSize, 100, HudPlacement.SizeStep, "%"),
        hudUp = new("HudHeight", HudPlacement.MinUp, HudPlacement.MaxUp, 0, suffix: " cm"),
        hudRight = new("HudSideways", -HudPlacement.MaxRight, HudPlacement.MaxRight, 0, suffix: " cm");
    private readonly AppearanceSwitch modernInterface = new();
    private readonly Button useNew = Button("Use the new launcher", "UseNewLauncher");
    private readonly RenderScaleSlider renderScale = new() { Name = "VrRenderScale", AccessibleName = "VR render scale" };
    // Graphics -> VR rendering -> Field of view and Crop (GRID2VR's, the bridge's -gasvrfov).
    private readonly RenderScaleSlider vrFieldOfView = new(FieldOfView.Minimum, 100, FieldOfView.SuggestedMinimum, $"{FieldOfView.SuggestedMinimum}% suggested minimum")
        { Name = "VrFieldOfView", AccessibleName = "VR field of view" };
    private readonly ComboBox vrFieldOfViewCrop = new() { Name = "VrFieldOfViewCrop", AccessibleName = "Field of view crop", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly Button refreshHeadset = Button("Refresh headset", "RefreshHeadset");
    private readonly Label vrSummary = TextLabel("");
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
    // Controls -> Driving -> Force feedback -> Engine and Braking (bridge/rumble.cpp, -gasvrrumblefx).
    private readonly ValueSlider engineRumble = new("EngineRumble", 0, 100, Choices.DefaultEngineRumble, Choices.EffectStep, "%");
    private readonly ValueSlider brakeRumble = new("BrakeRumble", 0, 100, Choices.DefaultBrakeRumble, Choices.EffectStep, "%");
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
    private readonly ProfilePanel profiles = new(ProfileService.Open());
    // Launcher Practice / Race (RaceSession): the event the next Launch VR starts.
    private sealed record Option(string Id, string Label) { public override string ToString() => Label; }
    private readonly ComboBox launchMode = Choice("LaunchMode"), car = Choice("SessionCar"), track = Choice("SessionTrack"), opponentCars = Choice("OpponentCars"),
        timeOfDay = Choice("TimeOfDay");
    private readonly NumericUpDown laps = Count("Laps", RaceSession.MaxLaps), opponents = Count("Opponents", RaceSession.MaxOpponents);
    private readonly Label sessionSummary = TextLabel("");
    private readonly CheckBox vrCockpit = new() { Name = "VrCockpit", AccessibleName = "Start in the cockpit view", Text = "Start in the cockpit view", Checked = true, AutoSize = true };
    // chosenTime keeps Night while a route without a night version shows Day.
    private string chosenCar = RaceSession.DefaultCar, chosenTrack = RaceSession.DefaultTrack, chosenTime = "day";
    private bool applying;
    private readonly ToolTip tips = new() { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 15000, ShowAlways = true };
    private readonly List<SectionHeader> sectionHeaders = [];
    private LauncherWindow window = new();
    private bool windowLoaded;
    private LaunchProgressForm? launchProgress;

    internal ModernTabs Tabs { get; }
    internal IReadOnlyList<SectionHeader> SectionHeaders => sectionHeaders;
    internal LauncherWindow WindowPreferences => window;

    // problem: why this window opened instead of the new one.
    public MainForm(string? folder, string? probe, string? renderer, string? problem = null)
    {
        launcher = new(this, folder, probe, renderer);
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
        layout.Controls.Add(new LauncherHeader(BrandingImages.Logo(64), title, channel, viewPicker, help));
        state.Margin = new Padding(0, 8, 0, 16); layout.Controls.Add(state);
        Tabs = new ModernTabs { Name = "LauncherTabs", Dock = DockStyle.Fill };
        layout.Controls.Add(Tabs);

        // Launcher: Main (the session) and Difficulty (Practice and Race), as the Controls tab's pages.
        var launcherPage = new TabPage("Launcher") { Name = "LauncherPage", Padding = new Padding(8) };
        var sessionTabs = new ModernTabs { Name = "SessionTabs", Dock = DockStyle.Fill };
        launcherPage.Controls.Add(sessionTabs); Tabs.TabPages.Add(launcherPage);
        var mainColumns = Columns(Page(sessionTabs, "Main")); var main = mainColumns.First;
        Section(main, "Session");
        launchMode.Items.AddRange([new Option("Normal", "Normal"), new Option("Practice", "Practice"), new Option("Race", "Race")]);
        opponentCars.Items.AddRange([new Option("same", "Same car"), new Option("class", "Same discipline"), new Option("mixed", "Mixed")]);
        timeOfDay.Items.AddRange([new Option("day", "Day"), new Option("night", "Night")]); timeOfDay.SelectedIndex = 0;
        Field(main, "Launch mode", launchMode);
        Field(main, "Car", car);
        Field(main, "Track", track);
        Field(main, "Time of day", timeOfDay);
        Field(main, "Laps", laps);
        Field(main, "Opponents", opponents);
        Field(main, "Opponent cars", opponentCars);
        Field(main, "Camera", vrCockpit);
        sessionSummary.Name = "SessionSummary"; sessionSummary.Tag = "hint";
        main.Controls.Add(sessionSummary);
        main.Controls.Add(TextLabel(SettingHelp.SessionNotes));
        main.Controls.Add(TextLabel(SettingHelp.LaunchVrNotes));
        main = mainColumns.Second;
        Section(main, "Before you launch");
        main.Controls.Add(TextLabel(SettingHelp.BeforeVrNotes));
        main.Controls.Add(TextLabel(SettingHelp.BeforeLaunchNotes));

        InitializeDifficulty(Page(sessionTabs, "Difficulty"));

        var graphicsColumns = Columns(Page(Tabs, "Graphics")); var graphics = graphicsColumns.First;
        InitializeGraphicsPreset(graphics);
        Section(graphics, "VR rendering");
        Field(graphics, "VR render scale", renderScale);
        graphics.Controls.Add(refreshHeadset);
        vrSummary.Name = "VrResolutionSummary"; vrSummary.Tag = "hint";
        Field(graphics, "Next VR launch", vrSummary);
        graphics.Controls.Add(TextLabel(SettingHelp.RenderScaleNotes));
        Field(graphics, "Field of view", vrFieldOfView);
        foreach (var (id, label) in FieldOfView.Labels) vrFieldOfViewCrop.Items.Add(new Option(id, label));
        vrFieldOfViewCrop.SelectedIndex = 0;
        Field(graphics, "Crop", vrFieldOfViewCrop);
        graphics.Controls.Add(TextLabel(SettingHelp.FieldOfViewNotes));
        foreach (var (id, label) in TextureFilters.Labels) textureFiltering.Items.Add(new Option(id, label));
        textureFiltering.SelectedIndex = 1;
        Field(graphics, "Texture filtering", textureFiltering);
        graphics.Controls.Add(TextLabel(SettingHelp.TextureFilteringNotes));
        Field(graphics, "Classic colors", classicColor);
        graphics.Controls.Add(TextLabel(SettingHelp.ClassicColorNotes));
        foreach (var (id, label) in CockpitLights.Labels) cockpitLight.Items.Add(new Option(id, label));
        cockpitLight.SelectedIndex = 2;
        Field(graphics, "Cockpit light", cockpitLight);
        graphics.Controls.Add(TextLabel(SettingHelp.CockpitLightNotes));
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
            graphics.Controls.Add(TextLabel(SettingHelp.CockpitTextureNotes(pack)));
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
        graphics.Controls.Add(TextLabel(SettingHelp.HudPartsNotes));
        graphics.Controls.Add(TextLabel(SettingHelp.HudPlacementNotes));
        graphics.Controls.Add(TextLabel(SettingHelp.HudFollowNotes));
        Section(graphics, "VR screen");
        Field(graphics, "Distance", screenDistance);
        Field(graphics, "Intro shots", intro3d);
        graphics.Controls.Add(TextLabel(SettingHelp.ScreenNotes));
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
        controls.Controls.Add(TextLabel(SettingHelp.ShortcutNotes));
        Section(controls, "Controller / wheel buttons");
        deviceRecenterHint.Name = "RecenterDeviceHint"; deviceRecenterHint.Tag = "hint"; Field(controls, "Recenter", deviceRecenterHint);
        var recenterButtons = new FlowLayoutPanel { Name = "RecenterDeviceButtons", AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        recenterButtons.Controls.Add(bindRecenterDevice); recenterButtons.Controls.Add(clearRecenterDevice);
        controls.Controls.Add(recenterButtons);
        deviceFlatHint.Name = "FlatScreenDeviceHint"; deviceFlatHint.Tag = "hint"; Field(controls, "Flat screen", deviceFlatHint);
        var flatButtons = new FlowLayoutPanel { Name = "FlatScreenDeviceButtons", AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        flatButtons.Controls.Add(bindFlatDevice); flatButtons.Controls.Add(clearFlatDevice);
        controls.Controls.Add(flatButtons);
        controls.Controls.Add(TextLabel(SettingHelp.DeviceButtonNotes));
        Section(controls, "Recenter alignment");
        controls.Controls.Add(keepHorizonLevel);
        controls.Controls.Add(TextLabel(SettingHelp.AlignmentNotes));
        // GRID2VR's Driving page: bindings window (wizard, calibration, profiles) and live input.
        var driving = Page(controlTabs, "Driving");
        Section(driving, "Driving controls");
        drivingSummary.Name = "DrivingSummary"; drivingSummary.Tag = "hint";
        Field(driving, "Launcher bindings", drivingSummary);
        var drivingActions = new FlowLayoutPanel { Name = "DrivingActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        drivingActions.Controls.AddRange([drivingBindings, drivingLive]);
        driving.Controls.Add(drivingActions);
        driving.Controls.Add(TextLabel(DrivingControls.RuntimeNotice));
        driving.Controls.Add(TextLabel(SettingHelp.DrivingNotes));
        Section(driving, "Force feedback");
        Field(driving, "Launcher settings", ffbOverride);
        Field(driving, "Wheel weight", ffbWeight);
        Field(driving, "Strength", ffbStrength);
        Field(driving, "Vibration", ffbVibration);
        driving.Controls.Add(TextLabel(SettingHelp.ForceFeedbackNotes));
        Field(driving, "Controller rumble", rumbleStrength);
        driving.Controls.Add(TextLabel(SettingHelp.RumbleNotes));
        Field(driving, "Engine", engineRumble);
        Field(driving, "Braking", brakeRumble);
        driving.Controls.Add(TextLabel(SettingHelp.RumbleEffectNotes));
        Section(driving, "Cockpit steering wheel");
        foreach (var (id, label) in CockpitWheels.Labels) cockpitWheel.Items.Add(new Option(id, label));
        cockpitWheel.SelectedIndex = 0;
        Field(driving, "Cockpit wheel", cockpitWheel);
        Field(driving, "Your wheel's rotation (°)", wheelRotation);
        driving.Controls.Add(TextLabel(SettingHelp.CockpitWheelNotes));
        Field(driving, "Steering corrections", steeringCorrections);
        driving.Controls.Add(TextLabel(SettingHelp.SteeringCorrectionNotes));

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
        seat.Controls.Add(TextLabel(SettingHelp.SeatNotes));
        InitializePanelControls(seat);

        var settingColumns = Columns(Page(Tabs, "Settings")); var settings = settingColumns.First;
        Section(settings, "Paths and runtime");
        Field(settings, "Game folder", gamePath);
        settings.Controls.Add(browse);
        settings.Controls.Add(TextLabel(SettingHelp.GameFolderNotes));
        runtime.Items.AddRange(OpenXrRuntimes.Choices.Cast<object>().ToArray());
        runtime.SelectedItem = OpenXrRuntimes.Default;
        runtime.FormattingEnabled = true;
        runtime.Format += (_, e) => { if (e.ListItem is OpenXrRuntimes.Default) e.Value = OpenXrRuntimes.DefaultLabel; };
        Field(settings, "VR runtime", runtime);
        runtimeStatus.Name = "VrRuntimeStatus"; runtimeStatus.Tag = "hint"; settings.Controls.Add(runtimeStatus);
        settings.Controls.Add(TextLabel(SettingHelp.RuntimeNotes));
        Field(settings, "Skip intro / logos", skipIntro);
        settings.Controls.Add(TextLabel(SettingHelp.SkipIntroNotes));
        Section(settings, "Diagnostics");
        Field(settings, "Diagnostic logging", diagnosticLogging);
        Field(settings, "Performance display", performanceDisplay);
        settings.Controls.Add(TextLabel(SettingHelp.DiagnosticsNotes));
        var history = Button("Log history", "LogHistory");
        history.Click += (_, _) => launcher.OpenLogs(Installation.SessionDirectory);
        settings.Controls.Add(history);
        settings.Controls.Add(TextLabel(SettingHelp.LogHistoryNotes));
        Section(settings, "Headset check");
        settings.Controls.Add(TextLabel(SettingHelp.HeadsetCheckNotes));
        var probeActions = new FlowLayoutPanel { Name = "HeadsetCheckActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        var probeLogs = Button("Headset logs", "HeadsetLogs");
        probeLogs.Click += (_, _) => launcher.OpenLogs(Installation.LogDirectory);
        probeActions.Controls.AddRange([query, pattern, probeLogs]);
        settings.Controls.Add(probeActions);
        if (probe is null) settings.Controls.Add(TextLabel(SettingHelp.NoProbeNotes));
        Section(settings, "VR compatibility");
        layerBypassSummary.Name = "VrCompatibilitySummary";
        settings.Controls.Add(layerBypassSummary); settings.Controls.Add(manageLayers);
        settings.Controls.Add(TextLabel(SettingHelp.VrCompatibilityNotes));
        UpdateLayerBypassSummary();
        settings = settingColumns.Second;
        Section(settings, "Launcher preferences");
        settings.Controls.Add(useNew);
        settings.Controls.Add(TextLabel(SettingHelp.UseNewNotes));
        Field(settings, "Red style", modernInterface);
        settings.Controls.Add(TextLabel(SettingHelp.RedStyleNotes));
        settings.Controls.Add(defaults);
        settings.Controls.Add(TextLabel(SettingHelp.RestoreDefaultsNotes));

        // Profile: separate careers (Profiles.cs, bridge profile_storage.cpp), as GRID2VR's Profile tab.
        var profilePage = Page(Tabs, "Profile");
        Section(profilePage, "Career profiles");
        profilePage.Controls.Add(profiles);
        profiles.GameFolder = () => launcher.GameFolder;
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

        desktop.Click += async (_, _) => await launcher.LaunchDesktopAsync();
        vr.Click += async (_, _) => await launcher.LaunchVrAsync();
        save.Click += (_, _) => launcher.SaveChoices(true);
        recover.Click += async (_, _) => await launcher.RecoverAsync();
        logs.Click += (_, _) => launcher.OpenLogs();
        end.Click += async (_, _) => await launcher.EndSessionAsync();
        browse.Click += (_, _) => ChooseGame();
        query.Click += async (_, _) => await launcher.CheckHeadsetAsync(stereo: false);
        pattern.Click += async (_, _) => await launcher.CheckHeadsetAsync(stereo: true);
        manageLayers.Click += (_, _) => { using var dialog = new VrCompatibilityForm(); dialog.ShowDialog(this); UpdateLayerBypassSummary(); };
        Activated += (_, _) => UpdateLayerBypassSummary();
        defaults.Click += (_, _) => launcher.RestoreDefaults();
        hudFollow.CheckedChanged += (_, _) => ChoiceEdited();
        foreach (var hud in new[] { hudShow, hudDial, hudMinimap, hudCounters, hudPositions })
            hud.CheckedChanged += (_, _) => ChoiceEdited();
        hudDistance.ValueChanged += (_, _) => ChoiceEdited();
        hudSize.ValueChanged += (_, _) => ChoiceEdited();
        hudUp.ValueChanged += (_, _) => ChoiceEdited();
        hudRight.ValueChanged += (_, _) => ChoiceEdited();
        Activated += (_, _) => launcher.ReloadHudPlacement();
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
            seatKeyButtons[i].Click += (_, _) => { capturingSeatKey = index; seatKeyButtons[index].Text = ShortcutCapture.Waiting; notice.Text = ShortcutCapture.SeatPrompt(index); };
            seatKeyButtons[i].LostFocus += (_, _) => { if (capturingSeatKey == index) { capturingSeatKey = -1; UpdateSeatKeys(); } };
        }
        defaultSeatKeys.Click += (_, _) =>
        {
            seatKeys = SeatKeys.Parse(SeatKeys.Default); UpdateSeatKeys();
            ShowPanelControls(Current with { PanelPad = PanelPad.Default });
            ChoiceEdited();
            notice.Text = PanelControls.DefaultsNotice;
        };
        foreach (var value in new[] { seatRight, seatForward, seatUp }) value.ValueChanged += (_, _) => SeatEdited();
        resetSeat.Click += (_, _) => { applyingSeat = true; seatRight.Value = seatForward.Value = seatUp.Value = 0; applyingSeat = false; SeatEdited(); };
        resetAllSeats.Click += (_, _) => { notice.Text = SeatAdjustments.TryResetAll(); ShowSeat(); };
        newCockpitTextures.CheckedChanged += (_, _) => ChoiceEdited();
        installCockpitTextures.Click += async (_, _) => await launcher.EnsureCockpitTexturesAsync();
        installCockpitFile.Click += async (_, _) =>
        {
            using var open = new OpenFileDialog { Title = "Cockpit texture pack", Filter = $"{CockpitTexturePack.Current?.Asset}|{CockpitTexturePack.Current?.Asset}|ZIP files (*.zip)|*.zip" };
            if (open.ShowDialog(this) == DialogResult.OK) await launcher.EnsureCockpitTexturesAsync(open.FileName);
        };
        removeCockpitTextures.Click += async (_, _) => await launcher.RemoveCockpitTexturesAsync();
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
        refreshHeadset.Click += async (_, _) => await launcher.CheckHeadsetAsync(stereo: false);
        recenter.Click += (_, _) => { capturingRecenter = true; recenter.Text = ShortcutCapture.Waiting; notice.Text = ShortcutCapture.RecenterPrompt; EnableActions(); };
        recenter.LostFocus += (_, _) => { if (capturingRecenter) { capturingRecenter = false; UpdateRecenterLabel(); EnableActions(); } };
        keepHorizonLevel.CheckedChanged += (_, _) => ChoiceEdited();
        bindRecenterDevice.Click += (_, _) =>
        {
            try
            {
                using var dialog = new DrivingBindingForm("Recenter", false, deviceButtonOnly: true);
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Bindings.FirstOrDefault() is not { } binding) return;
                recenterDevice = DeviceRecenter.For(binding); UpdateDeviceRecenter(); ChoiceEdited();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Recenter button: " + error.Message; }
        };
        clearRecenterDevice.Click += (_, _) => { recenterDevice = null; UpdateDeviceRecenter(); ChoiceEdited(); };
        flatKeyButton.Click += (_, _) => { capturingFlat = true; flatKeyButton.Text = ShortcutCapture.Waiting; notice.Text = ShortcutCapture.FlatPrompt; EnableActions(); };
        flatKeyButton.LostFocus += (_, _) => { if (capturingFlat) { capturingFlat = false; UpdateFlatLabel(); EnableActions(); } };
        bindFlatDevice.Click += (_, _) =>
        {
            try
            {
                using var dialog = new DrivingBindingForm(FlatScreen.Action, false, deviceButtonOnly: true);
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Bindings.FirstOrDefault() is not { } binding) return;
                flatDevice = DeviceRecenter.For(binding, FlatScreen.Action); UpdateDeviceFlat(); ChoiceEdited();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice.Text = "Flat screen button: " + error.Message; }
        };
        clearFlatDevice.Click += (_, _) => { flatDevice = null; UpdateDeviceFlat(); ChoiceEdited(); };
        foreach (var combo in new[] { launchMode, car, track, opponentCars })
            combo.SelectedIndexChanged += (_, _) => SessionEdited();
        timeOfDay.SelectedIndexChanged += (_, _) =>
        {
            if (applying) return;
            if (launcher.Catalog.HasNight(chosenTrack) && timeOfDay.SelectedItem is Option o) chosenTime = o.Id;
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
        useNew.Click += (_, _) => launcher.SwitchLauncher(classic: false);
        InitializeViews();
        FormClosed += (_, _) => launchProgress?.Dispose();
        ConfigureTooltips(help);
        launcher.Open();
        if (problem is not null) notice.Text = notice.Text.Length == 0 ? problem : problem + Environment.NewLine + notice.Text;
        Shown += async (_, _) => await launcher.RefreshCockpitTexturesAsync();
        Disposed += (_, _) => launcher.Stop();
        Shown += async (_, _) => { if (!SelfTesting) await launcher.StartAsync(); };
    }

    private Choices Current => WithDesktopGraphics(WithDifficulty(shown with
    {
        ModernInterface = modernInterface.Checked, SkipIntro = skipIntro.Checked, Runtime = runtime.SelectedItem as string ?? OpenXrRuntimes.Default,
        DiagnosticLogging = diagnosticLogging.Checked, PerformanceDisplay = performanceDisplay.Checked,
        LaunchMode = (launchMode.SelectedItem as Option)?.Id ?? "Normal", Car = chosenCar, Track = chosenTrack, TimeOfDay = chosenTime,
        Laps = (int)laps.Value, Opponents = (int)opponents.Value, OpponentCars = (opponentCars.SelectedItem as Option)?.Id ?? "same", VrCockpit = vrCockpit.Checked,
        GraphicsQuality = graphicsQuality, VrMsaa = (vrMsaa.SelectedItem as Option)?.Id ?? GraphicsCatalog.GameSettings,
        VrRenderScale = renderScale.Value, VrFieldOfView = vrFieldOfView.Value, VrFieldOfViewCrop = FieldOfViewCrop,
        TextureFiltering = (textureFiltering.SelectedItem as Option)?.Id ?? TextureFilters.Sharp, ClassicColor = classicColor.Checked,
        CockpitLight = (cockpitLight.SelectedItem as Option)?.Id ?? CockpitLights.Always, NewCockpitTextures = newCockpitTextures.Checked,
        HudShow = hudShow.Checked, HudDial = hudDial.Checked, HudMinimap = hudMinimap.Checked, HudCounters = hudCounters.Checked, HudPositions = hudPositions.Checked,
        HudDistance = hudDistance.Value, HudSize = hudSize.Value, HudUp = hudUp.Value, HudRight = hudRight.Value, HudFollowView = hudFollow.Checked,
        ScreenDistance = screenDistance.Value, Intro3D = intro3d.Checked,
        RecenterKey = recenterKey, RecenterModifiers = recenterModifiers, RecenterDevice = recenterDevice, KeepHorizonLevel = keepHorizonLevel.Checked,
        FlatKey = flatKey, FlatModifiers = flatModifiers, FlatDevice = flatDevice,
        ForceFeedbackOverride = ffbOverride.Checked, ForceFeedbackStrength = ffbStrength.Value, ForceFeedbackWeight = ffbWeight.Value, ForceFeedbackVibration = ffbVibration.Value,
        RumbleStrength = rumbleStrength.Value, EngineRumble = engineRumble.Value, BrakeRumble = brakeRumble.Value,
        CockpitWheel = (cockpitWheel.SelectedItem as Option)?.Id ?? CockpitWheels.Game, WheelRotation = (int)wheelRotation.Value, RemoveSteeringCorrections = steeringCorrections.Checked,
        SeatKeys = SeatKeys.Format(seatKeys), PanelPad = PanelPadChoice, PanelWheel = PanelWheel.Format(panelWheel),
    }));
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

    // Time of day shows the chosen time where the route has a night version, and Day where it has not.
    private void ShowTimeOfDay()
    {
        var was = applying; applying = true;
        try { timeOfDay.SelectedIndex = chosenTime == "night" && launcher.Catalog.HasNight(chosenTrack) ? 1 : 0; }
        finally { applying = was; }
    }

    internal void UseCatalog(ContentCatalog value) => launcher.UseCatalog(value);

    private void ShowCatalog(ContentCatalog catalog)
    {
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
    }

    private void SelectSession()
    {
        car.SelectedItem = launcher.Catalog.Cars.FirstOrDefault(c => c.Id == chosenCar);
        track.SelectedItem = launcher.Catalog.Tracks.FirstOrDefault(t => t.Id == chosenTrack);
        ShowTimeOfDay();
    }

    private void ShowHudPlacement(HudPlacement hud)
    {
        hudDistance.Value = hud.Distance; hudSize.Value = hud.Size; hudUp.Value = hud.Up; hudRight.Value = hud.Right;
    }

    private void ApplyChoices(Choices choices)
    {
        shown = choices;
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
        presetEditor.ForgetUndo();
        ShowGraphics(choices);
        EnableActions();
    }

    private void ChoiceEdited() => launcher.ChoiceEdited();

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
        var advanced = window.ShowsAdvanced;
        window = window.Resized(ClientSize, DeviceDpi) with { AdvancedView = advanced };
        viewPicker.Advanced = advanced;
        ApplyCollapsedSections(collapsed);
        if (window.Maximized) WindowState = FormWindowState.Maximized;
        windowLoaded = true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (launcher.CheckingHeadset && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            notice.Text = "Waiting for the OpenXR check to finish before closing.";
            return;
        }
        if (windowLoaded) try { SaveWindow(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        base.OnFormClosing(e);
    }

    private void SaveWindow()
    {
        var maximized = WindowState == FormWindowState.Maximized;
        var size = maximized || WindowState == FormWindowState.Minimized ? RestoreBounds.Size - (Size - ClientSize) : ClientSize;
        window = window.Resized(size, DeviceDpi) with { Maximized = maximized };
        LauncherSettings.SaveWindow(window);
    }

    internal void ApplyCollapsedSections(string? collapsedTitles)
    {
        var collapsed = (window with { CollapsedSections = collapsedTitles }).Collapsed();
        foreach (var header in sectionHeaders) header.Collapsed = collapsed.Contains(header.Title);
    }

    private void EnableActions()
    {
        var can = launcher.Actions();
        gamePath.Text = launcher.GameFolder ?? "";
        desktop.Enabled = can.LaunchDesktop;
        profiles.SetIdle(can.ChangeProfile);
        useNew.Enabled = can.SwitchLauncher;
        desktop.AccessibleDescription = can.DesktopDescription;
        vr.Enabled = can.LaunchVr;
        vr.AccessibleDescription = can.VrDescription;
        save.Enabled = can.Save;
        recover.Enabled = can.Recover;
        end.Visible = can.SessionRunning;
        end.Enabled = can.EndSession;
        browse.Enabled = can.Idle;
        query.Enabled = pattern.Enabled = refreshHeadset.Enabled = can.CheckHeadset;
        defaults.Enabled = can.Idle;
        launchMode.Enabled = can.Idle;
        car.Enabled = track.Enabled = laps.Enabled = can.Event;
        timeOfDay.Enabled = can.TimeOfDay;
        vrCockpit.Enabled = can.Camera;
        hudParts.Enabled = hudShow.Checked;
        drivingBindings.Enabled = can.DrivingControls;
        opponents.Enabled = opponentCars.Enabled = can.Opponents;
        sessionSummary.Text = can.SessionSummary;
        recenter.Enabled = can.Editable;
        bindRecenterDevice.Enabled = can.Idle;
        clearRecenterDevice.Enabled = can.Idle && recenterDevice is not null;
        flatKeyButton.Enabled = can.Editable;
        bindFlatDevice.Enabled = can.Idle;
        clearFlatDevice.Enabled = can.Idle && flatDevice is not null;
        runtime.Enabled = can.Editable;
        foreach (var button in seatKeyButtons) button.Enabled = can.Editable;
        defaultSeatKeys.Enabled = can.Editable;
        EnablePanelControls(can.Editable);
        seatCar.Enabled = seatRight.Enabled = seatForward.Enabled = seatUp.Enabled = resetSeat.Enabled = resetAllSeats.Enabled = can.Seat;
        cockpitTextureStatus.Text = launcher.CockpitTextureStatus;
        installCockpitTextures.Enabled = installCockpitFile.Enabled = can.InstallCockpitTextures;
        removeCockpitTextures.Enabled = can.RemoveCockpitTextures;
        EnableGraphicsEditors(can.Editable);
        UpdateSimpleContext(can);
        state.Text = can.Status;
    }

    private void ChooseGame()
    {
        using var dialog = new FolderBrowserDialog { Description = "Select your GRID Autosport folder.", ShowNewFolderButton = false, UseDescriptionForTitle = true };
        if (launcher.GameFolder is { } current) dialog.InitialDirectory = current;
        if (dialog.ShowDialog(this) == DialogResult.OK) launcher.ChooseGame(dialog.SelectedPath);
    }

    private void UpdateLayerBypassSummary() => layerBypassSummary.Text = VrApiLayers.RememberedSummary();

    private void UpdateRuntimeStatus()
    {
        var choice = runtime.SelectedItem as string ?? OpenXrRuntimes.Default;
        runtimeStatus.Text = OpenXrRuntimes.Describe(choice);
    }

    private void UpdateDeviceRecenter()
    {
        deviceRecenterHint.Text = DeviceRecenter.Describe(recenterDevice);
        clearRecenterDevice.Enabled = bindRecenterDevice.Enabled && recenterDevice is not null;
    }

    private void UpdateDeviceFlat()
    {
        deviceFlatHint.Text = DeviceRecenter.Describe(flatDevice);
        clearFlatDevice.Enabled = bindFlatDevice.Enabled && flatDevice is not null;
    }

    private void UpdateFlatLabel()
    {
        flatKeyButton.Text = FlatScreen.Label(flatKey, flatModifiers);
        flatHint.Text = FlatScreen.Hint(flatKey, flatModifiers);
    }

    private void UpdateRecenterLabel()
    {
        recenter.Text = RecenterShortcut.Label(recenterKey, recenterModifiers);
        recenterHint.Text = RecenterShortcut.Hint(recenterKey, recenterModifiers);
    }

    // The next key press becomes the shortcut being changed (ShortcutCapture).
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

    private static int KeyCode(Keys keyData) => (int)(keyData & Keys.KeyCode);
    private static int Modifiers(Keys keyData) =>
        ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Alt) != 0 ? 2 : 0) | ((keyData & Keys.Shift) != 0 ? 4 : 0);

    // Tells the player what a captured key did, once its own label is up to date.
    private bool Captured(CapturedKey captured)
    {
        if (captured.Changed is not null) ChoiceEdited(); else if (captured.Finished) EnableActions();
        if (captured.Notice is { } message) notice.Text = message;
        return true;
    }

    internal bool CaptureSeatKey(Keys keyData)
    {
        if (capturingSeatKey < 0) return false;
        var captured = ShortcutCapture.Seat(Current, capturingSeatKey, KeyCode(keyData), Modifiers(keyData));
        if (captured.Changed is { } changed) seatKeys = SeatKeys.Parse(changed.SeatKeys);
        if (captured.Finished) { capturingSeatKey = -1; UpdateSeatKeys(); }
        return Captured(captured);
    }

    private void UpdateSeatKeys()
    {
        for (var i = 0; i < seatKeyButtons.Length; ++i) seatKeyButtons[i].Text = SeatKeys.Label(seatKeys[i]);
    }

    internal bool CaptureRecenterKey(Keys keyData)
    {
        if (!capturingRecenter) return false;
        var captured = ShortcutCapture.Recenter(Current, KeyCode(keyData), Modifiers(keyData));
        if (captured.Changed is { } changed) (recenterKey, recenterModifiers) = (changed.RecenterKey, changed.RecenterModifiers);
        if (captured.Finished) { capturingRecenter = false; UpdateRecenterLabel(); }
        return Captured(captured);
    }

    internal bool CaptureFlatKey(Keys keyData)
    {
        if (!capturingFlat) return false;
        var captured = ShortcutCapture.Flat(Current, KeyCode(keyData), Modifiers(keyData));
        if (captured.Changed is { } changed) (flatKey, flatModifiers) = (changed.FlatKey, changed.FlatModifiers);
        if (captured.Finished) { capturingFlat = false; UpdateFlatLabel(); }
        return Captured(captured);
    }

    internal void UpdateDrivingSummary() => drivingSummary.Text = DrivingControls.SavedSummary();

    internal void UpdateVrSummary() => vrSummary.Text = HeadsetResolution.NextLaunch(launcher.Headset, Current);

    internal void UseHeadset(HeadsetResolution? value) => launcher.UseHeadset(value);

    private void ShowAbout()
    {
        using var about = new AboutForm(launcher.GameFolder, !launcher.Busy);
        about.ShowDialog(this);
    }

    private void ConfigureTooltips(Control help)
    {
        foreach (var (editor, setting) in new (Control, string)[]
        {
            (launchMode, nameof(Choices.LaunchMode)), (car, nameof(Choices.Car)), (track, nameof(Choices.Track)), (timeOfDay, nameof(Choices.TimeOfDay)),
            (laps, nameof(Choices.Laps)), (opponents, nameof(Choices.Opponents)), (opponentCars, nameof(Choices.OpponentCars)), (vrCockpit, nameof(Choices.VrCockpit)),
            (launcherDifficulty, nameof(Choices.LauncherDifficulty)), (transmission, nameof(Choices.Transmission)), (aiDifficulty, nameof(Choices.AiDifficulty)), (flashbacks, nameof(Choices.Flashbacks)),
            (recenter, nameof(Choices.RecenterKey)), (flatKeyButton, nameof(Choices.FlatKey)), (bindFlatDevice, nameof(Choices.FlatDevice)), (hudShow, nameof(Choices.HudShow)),
            (hudDial, nameof(Choices.HudDial)), (hudMinimap, nameof(Choices.HudMinimap)), (hudCounters, nameof(Choices.HudCounters)), (hudPositions, nameof(Choices.HudPositions)),
            (ffbOverride, nameof(Choices.ForceFeedbackOverride)), (cockpitWheel, nameof(Choices.CockpitWheel)), (steeringCorrections, nameof(Choices.RemoveSteeringCorrections)), (rumbleStrength, nameof(Choices.RumbleStrength)),
            (engineRumble, nameof(Choices.EngineRumble)), (brakeRumble, nameof(Choices.BrakeRumble)), (wheelRotation, nameof(Choices.WheelRotation)), (textureFiltering, nameof(Choices.TextureFiltering)),
            (cockpitLight, nameof(Choices.CockpitLight)), (vrFieldOfView, nameof(Choices.VrFieldOfView)), (vrFieldOfViewCrop, nameof(Choices.VrFieldOfViewCrop)), (classicColor, nameof(Choices.ClassicColor)),
            (diagnosticLogging, nameof(Choices.DiagnosticLogging)), (performanceDisplay, nameof(Choices.PerformanceDisplay)), (skipIntro, nameof(Choices.SkipIntro)), (intro3d, nameof(Choices.Intro3D)),
            (screenDistance, nameof(Choices.ScreenDistance)), (hudDistance, nameof(Choices.HudDistance)), (hudSize, nameof(Choices.HudSize)), (hudUp, nameof(Choices.HudUp)),
            (hudRight, nameof(Choices.HudRight)),
        }) tips.SetToolTip(editor, SettingHelp.For(setting));
        tips.SetToolTip(help, "Help / About. You can also press F1.");
        tips.SetToolTip(desktop, "Start the game on the desktop: the unmodified game for Normal, or the selected Practice or Race. Session files are removed when the game exits.");
        tips.SetToolTip(vr, "Check the headset, add the VR files and start the game. The files are removed when the game exits.");
        tips.SetToolTip(save, "Keep your launcher choices without launching.");
        tips.SetToolTip(recover, SettingHelp.RestoreFilesTip);
        tips.SetToolTip(end, "Close this session's game (as its close button does) and restore the original game files. In Practice and Race, the game's pause menu also has Quit.");
        tips.SetToolTip(logs, "Open the latest session folder, or the headset logs if no session is available.");
        tips.SetToolTip(refreshHeadset, SettingHelp.RefreshHeadsetTip);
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
        var (saved, summary) = SeatAdjustments.Describe((seatCar.SelectedItem as CarItem)?.Id);
        seatSummary.Text = summary;
        if (saved is not { } offset) return;
        applyingSeat = true;
        try { seatRight.Value = offset.Right / 10m; seatForward.Value = offset.Forward / 10m; seatUp.Value = offset.Up / 10m; }
        finally { applyingSeat = false; }
    }

    // Saves the chosen car's seat position as soon as a value changes.
    private void SeatEdited()
    {
        if (applyingSeat || seatCar.SelectedItem is not CarItem chosen) return;
        if (SeatAdjustments.TrySet(chosen.Id, SeatOffset.FromCentimetres(seatRight.Value, seatUp.Value, seatForward.Value)) is { } problem) notice.Text = problem;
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
        header.CollapsedChanged += (_, _) => window = window.WithCollapsed(header.Title, header.Collapsed);
        sectionHeaders.Add(header); content.Controls.Add(header);
    }
    private static void Field(Control content, string title, Control control) => content.Controls.Add(new SettingRow(title, control));
}
