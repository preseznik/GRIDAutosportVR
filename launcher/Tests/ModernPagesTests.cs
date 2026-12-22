namespace GRIDAutosportVR.Wpf;

using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The pages: every setting shown, returned and changed by hand, and the files they save against Classic's.
internal static partial class ModernWindowTests
{
    private static readonly HashSet<string> byHand = []; // Settings an editor changed.
    private static readonly PropertyInfo[] Settings = typeof(Choices).GetProperties(BindingFlags.Instance | BindingFlags.Public);
    private static readonly DrivingBinding WheelButton = new() { Action = "Any", Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{C262046D-0000-0000-0000-504944564944}", Input = "di_button_3" };

    private static LauncherPage[] AdvancedPages(ModernWindow window) => (LauncherPage[])typeof(ModernWindow).GetField("advancedPages", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
    private static LauncherPage QuickStart(ModernWindow window) => (LauncherPage)typeof(ModernWindow).GetField("quickStart", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    // What the Advanced pages' editors alone say, after showing these choices.
    private static Choices ThroughEditors(ModernWindow window, Choices choices)
    {
        foreach (var page in AdvancedPages(window)) page.Show(choices);
        var edited = AdvancedPages(window).Aggregate(new Choices(), (all, page) => page.Apply(all));
        foreach (var page in AdvancedPages(window)) page.Show(Shown(window));
        return edited;
    }

    private static void EveryChoiceSurvives()
    {
        var sample = LauncherControllerTests.EveryChoice();
        LauncherSettings.Save(sample);
        var window = Open();
        try
        {
            window.Launcher.UseCatalog(Catalog);
            Check(Shown(window) == sample, "the new window changes a setting it loads");
            Check(!Find<Button>(window, "SaveSettings").IsEnabled);
            // Every setting has an editor in the Advanced view, and one that shows and returns it.
            var edited = ThroughEditors(window, sample);
            foreach (var property in Settings) Check(Equals(property.GetValue(edited), property.GetValue(sample)), $"no page returns {property.Name}: {property.GetValue(edited)}, not {property.GetValue(sample)}");
            Check(ThroughEditors(window, new Choices()) == new Choices());
            // Quick start changes nothing it shows, and nothing it does not show.
            foreach (var choices in new[] { sample, new Choices() })
            {
                QuickStart(window).Show(choices);
                Check(QuickStart(window).Apply(choices) == choices);
            }

            // One edit, saved: nothing else in the file changes.
            Pick(window, "LaunchMode", "Practice");
            Check(Find<Button>(window, "SaveSettings").IsEnabled && window.Notice.StartsWith("Unsaved changes"));
            Press(Find<Button>(window, "SaveSettings"));
            Check(LauncherSettings.Load() == sample with { LaunchMode = "Practice" } && !Find<Button>(window, "SaveSettings").IsEnabled && window.Notice == "Settings saved for the next launch.");
            // Opening every page edits nothing.
            foreach (var page in new[] { "Graphics", "Controls", "Settings", "Profile", "Session" }) Go(window, page);
            Check(Shown(window) == sample with { LaunchMode = "Practice" } && !Find<Button>(window, "SaveSettings").IsEnabled && !LauncherAppearance.Modern);
            Go(window, "Settings");
            Press(Find<Button>(window, "LauncherDefaults"));
            Check(Shown(window) == new Choices() && LauncherAppearance.Modern && Find<Button>(window, "SaveSettings").IsEnabled && window.Notice.StartsWith("Launcher defaults restored."));

            // Settings changed by the launcher itself, on an open page and on a closed one.
            ((ILauncherView)window).ShowHudPlacement(new(2m, 80, 5, -10));
            Go(window, "Controls");
            ((ILauncherView)window).ShowDeviceButtons(sample.RecenterDevice, sample.FlatDevice);
            Check(Shown(window) == new Choices().WithHud(new(2m, 80, 5, -10)) with { RecenterDevice = sample.RecenterDevice, FlatDevice = sample.FlatDevice });
            Check(Find<TextBlock>(window, "RecenterDeviceName").Text == DeviceRecenter.Describe(sample.RecenterDevice));
            Go(window, "Graphics");
            Check(Find<ValueSlider>(window, "HudSize").Value == 80 && Find<ValueSlider>(window, "HudUp").Value == -10);
        }
        finally { window.Close(); Forget(); }
    }

    // Every setting, one by one and all together, as Classic saves it and as the new pages do.
    private static void SameFiles()
    {
        var sample = LauncherControllerTests.EveryChoice();
        var defaults = new Choices();
        var cases = Settings.Select(property => (property.Name, Choices: With(defaults, property, property.GetValue(sample)))).Append(("nothing", defaults)).Append(("everything", sample))
            .Append(("whole metres", defaults with { HudDistance = 2m, ScreenDistance = 3m })).ToList();
        var window = Open();
        using var classic = new MainForm(null, null, null);
        try
        {
            window.Launcher.UseCatalog(Catalog); classic.UseCatalog(Catalog);
            foreach (var (name, choices) in cases)
            {
                ((ILauncherView)classic).ShowChoices(choices);
                var expected = Saved(((ILauncherView)classic).Choices);
                var actual = Saved(ThroughEditors(window, choices));
                Check(expected == actual, $"changing {name}, the new pages save another file than Classic");
            }
        }
        finally { window.Close(); Forget(); }

        static Choices With(Choices choices, PropertyInfo property, object? value) { var copy = choices with { }; property.SetValue(copy, value); return copy; }
        static string Saved(Choices choices)
        {
            Forget();
            LauncherSettings.Save(choices);
            return File.ReadAllText(LauncherSettings.SettingsPath) + "\0" + (File.Exists(HudPlacementFile.FilePath) ? File.ReadAllText(HudPlacementFile.FilePath) : "");
        }
    }

    private static void Forget() { File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); }

    // ==== By hand ====

    private sealed class Editor(ModernWindow window)
    {
        public Choices Expected = Shown(window);

        public void Edit(Action edit, Func<Choices, Choices> change)
        {
            edit(); Settle();
            var before = Expected;
            Expected = change(before);
            foreach (var property in Settings) if (!Equals(property.GetValue(before), property.GetValue(Expected))) byHand.Add(property.Name);
            Check(Shown(window) == Expected, $"after {change(new Choices())}: {Shown(window)}");
            Check(Find<Button>(window, "SaveSettings").IsEnabled, "the launcher hears of " + change(new Choices()));
        }
        public void Switch(string name, Func<Choices, Choices> change) => Edit(() => Press(Find<CheckBox>(window, name)), change);
        public void Choose(string list, string id, Func<Choices, Choices> change) => Edit(() => Pick(window, list, id), change);
        public void Type(string number, string words, Func<Choices, Choices> change) => Edit(() => Find<TextBox>(Find<NumberEditor>(window, number), "PART_Value").Text = words, change);
        public void Capture(string key, Key pressed, ModifierKeys held, Func<Choices, Choices> change, string notice) =>
            Edit(() => { Await(Find<KeyButton>(window, key)); Find<KeyButton>(window, key).Take(pressed, held); Check(window.Notice == notice, window.Notice); }, change);

        // Saved, the file is the one Classic writes for the same choices.
        public void Save()
        {
            Press(Find<Button>(window, "SaveSettings"));
            Check(LauncherSettings.Load() == Expected);
            var written = File.ReadAllText(LauncherSettings.SettingsPath);
            using var classic = new MainForm(null, null, null);
            ((ILauncherView)classic).ShowChoices(Expected);
            Forget(); LauncherSettings.Save(((ILauncherView)classic).Choices);
            Check(File.ReadAllText(LauncherSettings.SettingsPath) == written, "Classic writes another file");
            Named(window);
        }
    }

    // Every editor and button on the open page has a name for screen readers.
    private static void Named(ModernWindow window)
    {
        foreach (var control in Descendants(Find<ContentControl>(window, "PageHost")).OfType<Control>().Where(control => control is Selector or Stepper or CheckBox or TextBox or KeyButton or Button or Slider))
            Check(UIElementAutomationPeer.CreatePeerForElement(control).GetName().Length > 0, control.GetType().Name + " " + control.Name + " has no name");
    }

    private static bool Enabled(ModernWindow window, string name) => Find<FrameworkElement>(window, name).IsEnabled;
    private static string Text(ModernWindow window, string name) => Find<TextBlock>(window, name).Text;

    private static void EditingSession()
    {
        var window = Open();
        try
        {
            // Before the catalog loads, the chosen car and track are kept.
            Check(Shown(window) == new Choices());
            window.Launcher.UseCatalog(Catalog);
            var by = new Editor(window);

            Check(Enabled(window, "LaunchMode") && !Enabled(window, "SessionCar") && !Enabled(window, "Laps") && !Enabled(window, "VrCockpit") && !Enabled(window, "Opponents") && !Enabled(window, "Transmission") && Enabled(window, "LauncherDifficulty"));
            Check(Text(window, "PageLead") == "Normal: choose your car and event in the game's menus.");
            by.Choose("LaunchMode", "Practice", c => c with { LaunchMode = "Practice" });
            Check(window.Notice.StartsWith("Unsaved changes") && Enabled(window, "SessionCar") && Enabled(window, "Laps") && Enabled(window, "VrCockpit") && !Enabled(window, "Opponents") && !Enabled(window, "TimeOfDay"));
            Check(Find<TextBlock>(window, "NoNight").IsVisible, "a route without a night version says so");
            by.Choose("SessionTrack", "circuits/brands_hatch/route_0", c => c with { Track = "circuits/brands_hatch/route_0" });
            Check(Enabled(window, "TimeOfDay") && !Find<TextBlock>(window, "NoNight").IsVisible);
            by.Choose("TimeOfDay", "night", c => c with { TimeOfDay = "night" });
            // Night stays chosen while a route without it shows Day.
            by.Choose("SessionTrack", "circuits/bathurst/route_0", c => c with { Track = "circuits/bathurst/route_0" });
            Check(Find<ListBox>(window, "TimeOfDay").SelectedItem is Choice { Id: "day" } && Text(window, "PageLead").Contains("runs by day"));
            by.Choose("SessionTrack", "circuits/brands_hatch/route_0", c => c with { Track = "circuits/brands_hatch/route_0" });
            Check(Find<ListBox>(window, "TimeOfDay").SelectedItem is Choice { Id: "night" });
            by.Choose("SessionCar", "r8l", c => c with { Car = "r8l" });
            by.Switch("VrCockpit", c => c with { VrCockpit = false });
            by.Choose("LaunchMode", "Race", c => c with { LaunchMode = "Race" });
            Check(Enabled(window, "Opponents") && Enabled(window, "OpponentCars"));
            by.Choose("OpponentCars", "class", c => c with { OpponentCars = "class" });

            // Numbers: the buttons, the keyboard, typing, and nonsense.
            var laps = Find<Stepper>(window, "Laps");
            by.Edit(() => Press(Find<ButtonBase>(laps, "PART_More")), c => c with { Laps = 4 });
            by.Edit(() => { for (var i = 0; i < 3; ++i) Press(Find<ButtonBase>(laps, "PART_Less")); }, c => c with { Laps = 1 });
            Check(!Find<ButtonBase>(laps, "PART_Less").IsEnabled && Find<ButtonBase>(laps, "PART_More").IsEnabled);
            var typed = Find<TextBox>(laps, "PART_Value");
            by.Edit(() => { typed.Text = "12"; Down(typed, Key.Enter); }, c => c with { Laps = 12 });
            by.Edit(() => Down(typed, Key.Up), c => c with { Laps = 13 });
            by.Edit(() => typed.Text = "05", c => c with { Laps = 5 }); // Counts at once; the box is tidied when it is left.
            Check(typed.Text == "05");
            by.Edit(() => typed.Text = "0", c => c);
            by.Edit(() => Down(typed, Key.Enter), c => c with { Laps = 1 });
            by.Edit(() => { typed.Text = "99"; Down(typed, Key.Enter); }, c => c with { Laps = RaceSession.MaxLaps });
            by.Edit(() => { typed.Text = "abc"; Down(typed, Key.Enter); }, c => c);
            Check(typed.Text == RaceSession.MaxLaps.ToString());
            by.Edit(() => Press(Find<ButtonBase>(Find<Stepper>(window, "Opponents"), "PART_More")), c => c with { Opponents = 8 });

            // Turning the wheel over a list changes nothing and reaches the page.
            var reached = 0;
            var scroll = Find<ScrollViewer>(window, "PageScroll");
            ((UIElement)scroll.Content).MouseWheel += (_, _) => ++reached;
            foreach (var name in new[] { "SessionCar", "LaunchMode" })
                by.Edit(() => { var list = Find<Selector>(window, name); list.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent }); }, c => c);
            Check(reached >= 1, "the page gets the wheel turned over a list");

            // Difficulty.
            by.Switch("LauncherDifficulty", c => c with { LauncherDifficulty = true });
            Check(Enabled(window, "Transmission") && Enabled(window, "Abs"));
            by.Choose("Transmission", "clutch-h", c => c with { Transmission = "clutch-h" });
            by.Choose("AiDifficulty", "4", c => c with { AiDifficulty = 4 });
            by.Choose("Damage", "visual", c => c with { FullDamage = false });
            by.Choose("Flashbacks", "6", c => c with { Flashbacks = 6 });
            by.Switch("Abs", c => c with { Abs = false });
            by.Switch("TractionControl", c => c with { TractionControl = false });
            by.Switch("StabilityControl", c => c with { StabilityControl = true });
            by.Switch("CorneringAssist", c => c with { CorneringAssist = true });
            by.Switch("SteeringAssist", c => c with { SteeringAssist = true });
            by.Save();
        }
        finally { window.Close(); Forget(); }
    }

    // A key as Windows sends it. System: with Alt, or F10.
    // Someone using this PC meanwhile takes the focus away, which ends the wait as it should: ask again.
    private static void Await(KeyButton button) { for (var i = 0; i < 9 && !button.Waiting; ++i) Press(button); }

    private static bool Down(UIElement target, Key key, bool system = false)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        if (system) typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(press, null);
        target.RaiseEvent(press);
        return press.Handled;
    }

    private static void EditingGraphics()
    {
        var window = Open();
        try
        {
            var by = new Editor(window);
            Go(window, "Graphics");
            by.Type("VrRenderScale", "135", c => c with { VrRenderScale = 135 });
            by.Edit(() => Find<Slider>(Find<ValueSlider>(window, "VrRenderScale"), "PART_Slider").Value = 110, c => c with { VrRenderScale = 110 });
            Check(Find<TextBox>(Find<ValueSlider>(window, "VrRenderScale"), "PART_Value").Text == "110%");
            by.Edit(() => Down(Find<TextBox>(Find<ValueSlider>(window, "VrRenderScale"), "PART_Value"), Key.Down), c => c with { VrRenderScale = 109 });
            by.Type("VrFieldOfView", "80 %", c => c with { VrFieldOfView = 80 });
            by.Choose("VrFieldOfViewCrop", FieldOfView.Vertical, c => c with { VrFieldOfViewCrop = FieldOfView.Vertical });
            by.Choose("TextureFiltering", TextureFilters.Steady, c => c with { TextureFiltering = TextureFilters.Steady });
            by.Switch("ClassicColor", c => c with { ClassicColor = true });
            by.Choose("CockpitLight", CockpitLights.Night, c => c with { CockpitLight = CockpitLights.Night });

            by.Switch("HudDial", c => c with { HudDial = false });
            by.Switch("HudMinimap", c => c with { HudMinimap = false });
            by.Switch("HudCounters", c => c with { HudCounters = false });
            by.Switch("HudPositions", c => c with { HudPositions = false });
            by.Switch("HudShow", c => c with { HudShow = false });
            Check(!Enabled(window, "HudMinimap") && Enabled(window, "HudSize"));
            // Either decimal sign, and a value between two steps goes to the nearer one.
            by.Type("HudDistance", "1.35", c => c with { HudDistance = 1.35m });
            by.Type("HudDistance", "2.01 m", c => c with { HudDistance = 2m });
            by.Type("HudSize", "85%", c => c with { HudSize = 85 });
            by.Type("HudUp", "-10", c => c with { HudUp = -10 });
            by.Type("HudRight", "7 cm", c => c with { HudRight = 7 });
            by.Switch("HudFollowView", c => c with { HudFollowView = true });
            by.Edit(() => Find<Slider>(Find<ValueSlider>(window, "ScreenDistance"), "PART_Slider").Value = 3, c => c with { ScreenDistance = 3m });
            by.Switch("Intro3D", c => c with { Intro3D = true });
            by.Switch("DesktopVSync", c => c with { DesktopVSync = false });
            by.Choose("DesktopMsaa", "off", c => c with { DesktopMsaa = "off" });
            by.Choose("DesktopDisplay", "window", c => c with { DesktopDisplay = "window" });
            if (CockpitTexturePack.Current is not null) by.Switch("NewCockpitTextures", c => c with { NewCockpitTextures = true });
            else byHand.Add(nameof(Choices.NewCockpitTextures));

            // One quality setting: the others start from what the page shows.
            by.Choose("OtherPresets", "high", c => c with { GraphicsQuality = GraphicsCatalog.ApplyPreset("high", c.VrMsaa, c.VrRenderScale).Quality });
            by.Choose("QualityShadows", "ultra", c => c with { GraphicsQuality = Shown(window).GraphicsQuality });
            var quality = GraphicsCatalog.Decode(by.Expected.GraphicsQuality)!;
            Check(quality["Shadows"] == "ultra" && quality.All(each => each.Key == "Shadows" || each.Value == GraphicsCatalog.Preset("high").Values[each.Key]));
            Check(Find<ComboBox>(window, "OtherPresets") is { SelectedItem: null, Tag: "Custom" } && Text(window, "PageTitle") == "Graphics" && !Enabled(window, "QualityIntelAoit"));
            by.Choose("VrMsaa", "off", c => c with { VrMsaa = "off" });
            by.Save();
        }
        finally { window.Close(); Forget(); }
    }

    private static void Presets()
    {
        var window = Open();
        try
        {
            window.Launcher.UseHeadset(SelfTests.Quest3);
            Go(window, "Graphics");
            string? Card() => (Find<ListBox>(window, "PresetCards").SelectedItem as Choice)?.Id;
            string Hint() => Find<TextBox>(window, "PresetHint").Text;
            Check(Card() == GraphicsCatalog.GameSettings && !Enabled(window, "UndoPreset") && Hint() == GraphicsPresetEditor.Explain(GraphicsCatalog.GameSettings));
            Pick(window, "PresetCards", GraphicsCatalog.Potato); Settle();
            Check(Shown(window) is { VrRenderScale: GraphicsCatalog.PotatoScale, VrMsaa: "off" } && Find<ValueSlider>(window, "VrRenderScale").Value == GraphicsCatalog.PotatoScale && window.Notice.StartsWith("Potato selected") && Enabled(window, "UndoPreset"));
            Check(Hint().StartsWith("Potato: Ultra Low quality") && ((Choice)Find<ComboBox>(window, "QualityShadows").SelectedItem).Id == GraphicsCatalog.Decode(Shown(window).GraphicsQuality)!["Shadows"]);
            Press(Find<Button>(window, "UndoPreset"));
            Check(Shown(window) == new Choices() && Card() == GraphicsCatalog.GameSettings && !Enabled(window, "UndoPreset") && window.Notice.StartsWith("Previous graphics restored."));

            // The undo survives a change of page and an unrelated edit, not an edit of what it would restore.
            Pick(window, "PresetCards", GraphicsCatalog.Balanced); Settle();
            Go(window, "Settings"); Press(Find<CheckBox>(window, "SkipIntro")); Go(window, "Graphics");
            Check(Enabled(window, "UndoPreset"));
            Find<ValueSlider>(window, "VrRenderScale").Value = 90; Settle();
            Check(!Enabled(window, "UndoPreset") && Card() == GraphicsCatalog.Balanced);

            // A recommendation explains itself until the next change.
            Press(Find<Button>(window, "RecommendGraphics"));
            var reason = Hint();
            Check(reason.Length > 0 && reason != GraphicsPresetEditor.Explain(GraphicsPresetEditor.PresetId(Shown(window))) && (window.Notice.StartsWith("Recommended") || window.Notice.StartsWith("Your current graphics")), reason);
            Pick(window, "VrMsaa", "4xmsaa"); Settle();
            Check(Hint() == GraphicsPresetEditor.Explain(GraphicsPresetEditor.PresetId(Shown(window))));
            Pick(window, "OtherPresets", "ultra"); Settle();
            Check(Card() is null && Find<ComboBox>(window, "OtherPresets").SelectedItem is Choice { Id: "ultra" } && Shown(window).VrMsaa == "4xmsaa");
        }
        finally { window.Close(); Forget(); }
    }

    private static void EditingControls()
    {
        var window = Open();
        try
        {
            window.Launcher.UseCatalog(Catalog);
            var by = new Editor(window);
            Go(window, "Controls");

            // The recenter key: nothing else can start while one is awaited.
            var recenter = Find<KeyButton>(window, "RecenterKey");
            Check(recenter is { Label: "F10", Waiting: false } && UIElementAutomationPeer.CreatePeerForElement(recenter).GetName() == "Recenter: F10");
            Await(recenter);
            Check(recenter is { Waiting: true, Content: ShortcutCapture.Waiting } && window.Notice == ShortcutCapture.RecenterPrompt && ((ILauncherView)window).CapturingShortcut && !Enabled(window, "BindRecenter") && !Enabled(window, "SaveSettings"));
            recenter.Take(Key.LeftCtrl, ModifierKeys.Control);
            Check(recenter.Waiting, "Ctrl waits for the key itself");
            recenter.Take(Key.F6, ModifierKeys.None);
            Check(recenter.Waiting && window.Notice == "F6 is the flat screen key; choose another.");
            recenter.Take(Key.Escape, ModifierKeys.None);
            Check(recenter is { Waiting: false, Content: "F10" } && window.Notice == "Recenter shortcut unchanged." && Shown(window) == by.Expected && Enabled(window, "BindRecenter"));
            by.Capture("RecenterKey", Key.F9, ModifierKeys.Control | ModifierKeys.Shift, c => c with { RecenterKey = 120, RecenterModifiers = 5 }, "Recenter shortcut changed. Save settings or launch to keep it.");
            // Through the window, as Windows sends them: F10 and Alt arrive as system keys, and F1 is a key like any other.
            Await(recenter);
            Check(Down(recenter, Key.F10, system: true) && !recenter.Waiting && Shown(window).RecenterKey == 121, $"F10 becomes the key: {Shown(window).RecenterKey}, {window.Notice}");
            Await(recenter);
            Check(Down(recenter, Key.LeftAlt, system: true) && recenter.Waiting && Down(recenter, Key.F1) && !recenter.Waiting && Shown(window).RecenterKey == 112 && Asked(window).Question.Length == 0, "F1 becomes the key and opens no window");
            Check(Down(recenter, Key.F1) && Asked(window).Question == "About");
            by.Expected = Shown(window);
            Await(recenter); // Then a click elsewhere: the button loses the focus.
            recenter.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, recenter, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Check(!recenter.Waiting && window.Notice.Length == 0 && !((ILauncherView)window).CapturingShortcut);
            by.Capture("FlatScreenKey", Key.F7, ModifierKeys.Alt, c => c with { FlatKey = 118, FlatModifiers = 2 }, "Flat screen key changed. Save settings or launch to keep it.");
            by.Capture("FlatScreenKey", Key.Back, ModifierKeys.None, c => c with { FlatKey = 0, FlatModifiers = 0 }, "Flat screen: no key. Save settings or launch to keep it.");
            Check(Find<KeyButton>(window, "FlatScreenKey").Label == "No key");

            // Buttons of a controller or wheel.
            Check(!Enabled(window, "ClearRecenter") && !Enabled(window, "ClearFlat"));
            by.Edit(() => Press(Find<Button>(window, "BindRecenter")), c => c); // Cancelled.
            Asked(window).Bound = WheelButton;
            by.Edit(() => Press(Find<Button>(window, "BindRecenter")), c => c with { RecenterDevice = WheelButton with { Action = "Recenter" } });
            by.Edit(() => Press(Find<Button>(window, "BindFlat")), c => c with { FlatDevice = WheelButton with { Action = FlatScreen.Action } });
            Check(Asked(window).Question == FlatScreen.Action && Text(window, "FlatDeviceName") == DrivingInput.Description(WheelButton));
            by.Edit(() => Press(Find<Button>(window, "ClearFlat")), c => c with { FlatDevice = null });
            by.Switch("KeepHorizonLevel", c => c with { KeepHorizonLevel = false });
            Press(Find<Button>(window, "OpenLiveInput")); Check(Asked(window).Question == "Live input");
            Press(Find<Button>(window, "OpenDrivingControls")); Check(Asked(window).Question == "Driving controls" && window.Notice.StartsWith("Driving controls saved."));

            // Force feedback and rumble.
            Check(!Enabled(window, "ForceFeedbackStrength") && Enabled(window, "RumbleStrength") && !Enabled(window, "WheelRotation"));
            by.Switch("ForceFeedbackOverride", c => c with { ForceFeedbackOverride = true });
            by.Type("ForceFeedbackWeight", "70", c => c with { ForceFeedbackWeight = 70 });
            by.Type("ForceFeedbackStrength", "80", c => c with { ForceFeedbackStrength = 80 });
            by.Type("ForceFeedbackVibration", "0", c => c with { ForceFeedbackVibration = 0 });
            by.Type("RumbleStrength", "154", c => c with { RumbleStrength = 150 });
            by.Type("EngineRumble", "25", c => c with { EngineRumble = 25 });
            by.Type("BrakeRumble", "35", c => c with { BrakeRumble = 35 });
            by.Choose("CockpitWheel", CockpitWheels.Follow, c => c with { CockpitWheel = CockpitWheels.Follow });
            by.Edit(() => Press(Find<ButtonBase>(Find<Stepper>(window, "WheelRotation"), "PART_More")), c => c with { WheelRotation = 910 });
            by.Type("WheelRotation", "1080°", c => c with { WheelRotation = 1080 });
            by.Switch("RemoveSteeringCorrections", c => c with { RemoveSteeringCorrections = false });

            // The in-game panel's keys and buttons.
            by.Capture("SeatKey0", Key.O, ModifierKeys.None, c => c with { SeatKeys = "79" + SeatKeys.Default[1..] }, "Open the panel: O. Save settings or launch to keep it.".Replace("Open the panel", PanelControls.Actions[0]));
            Press(Find<KeyButton>(window, "SeatKey1")); Find<KeyButton>(window, "SeatKey1").Take(Key.O, ModifierKeys.None);
            Check(Find<KeyButton>(window, "SeatKey1").Waiting && window.Notice == "O is already " + PanelControls.Actions[0] + ".");
            Find<KeyButton>(window, "SeatKey1").Take(Key.Escape, ModifierKeys.None);
            by.Choose("PanelPad0", "a", c => c with { PanelPad = "a,up,down,left,right,lb,rb,lt,rt,x,none,b,y" });
            Check(window.Notice == PanelControls.MovedNotice("A", PanelControls.Save, 0) && Find<ComboBox>(window, "PanelPad10").SelectedItem is Choice { Id: "none" }, window.Notice);
            by.Edit(() => Press(Find<Button>(window, "PanelWheel3")), c => c with { PanelWheel = PanelWheel.Format(PanelWheel.Bind(new DrivingBinding?[PanelControls.Count], 3, WheelButton)) });
            Check(Enabled(window, "PanelWheelClear3") && !Enabled(window, "PanelWheelClear2"));
            by.Save();
            by.Edit(() => Press(Find<Button>(window, "PanelWheelClear3")), c => c with { PanelWheel = PanelWheel.Format(new DrivingBinding?[PanelControls.Count]) });
            by.Edit(() => Press(Find<Button>(window, "PanelDefaults")), c => c with { SeatKeys = SeatKeys.Default, PanelPad = PanelPad.Default });
            Check(window.Notice == PanelControls.DefaultsNotice);
        }
        finally { window.Close(); Forget(); }
    }

    // Seat positions are saved at once, apart from the settings.
    private static void Seat()
    {
        File.Delete(SeatAdjustments.FilePath);
        var window = Open();
        try
        {
            Go(window, "Controls");
            Check(!Enabled(window, "SeatRight") && Text(window, "SeatSummary") == "Choose your game folder to list its cars.");
            window.Launcher.UseCatalog(Catalog); Settle();
            Check(Enabled(window, "SeatRight") && Find<ComboBox>(window, "SeatCar").SelectedItem is CarItem { Id: "sls" } or CarItem { Id: "r8l" });
            Pick(window, "SeatCar", "r8l"); Settle();
            Press(Find<ButtonBase>(Find<Stepper>(window, "SeatRight"), "PART_More"));
            Find<TextBox>(Find<Stepper>(window, "SeatUp"), "PART_Value").Text = "-3.2 cm"; Settle();
            Check(SeatAdjustments.Load()["r8l"] == new SeatOffset(5, -32, 0) && !Enabled(window, "SaveSettings"), string.Join(", ", SeatAdjustments.Load()));
            Pick(window, "SeatCar", "sls"); Settle();
            Check(Find<Stepper>(window, "SeatUp").Value == 0);
            Pick(window, "SeatCar", "r8l"); Settle();
            Check(Find<Stepper>(window, "SeatUp").Value == -3.2m && Find<TextBox>(Find<Stepper>(window, "SeatRight"), "PART_Value").Text == .5m.ToString("F1") + " cm");
            Press(Find<Button>(window, "ResetSeat"));
            Check(SeatAdjustments.Load().GetValueOrDefault("r8l").IsZero && Find<Stepper>(window, "SeatUp").Value == 0);
            SeatAdjustments.Set("sls", new(10, 20, 30));
            Go(window, "Session"); Go(window, "Controls"); // Saved in the cockpit meanwhile.
            Pick(window, "SeatCar", "sls"); Settle();
            Check(Find<Stepper>(window, "SeatForward").Value == 3m);
            Press(Find<Button>(window, "ResetAllSeats"));
            Check(SeatAdjustments.Load().Count == 0 && window.Notice == "Seat positions reset for every car." && Find<Stepper>(window, "SeatForward").Value == 0);
        }
        finally { window.Close(); File.Delete(SeatAdjustments.FilePath); Forget(); }
    }

    private static void EditingSettings()
    {
        var window = Open();
        try
        {
            var by = new Editor(window);
            Go(window, "Settings");
            Check(Find<TextBox>(window, "GameFolder").Text.Length == 0 && Find<TextBlock>(window, "NoProbe").IsVisible && !Enabled(window, "CheckRuntime"));
            by.Choose("Runtime", OpenXrRuntimes.SteamVr, c => c with { Runtime = OpenXrRuntimes.SteamVr });
            Check(Text(window, "RuntimeStatus") == OpenXrRuntimes.Describe(OpenXrRuntimes.SteamVr));
            by.Switch("SkipIntro", c => c with { SkipIntro = true });
            by.Switch("DiagnosticLogging", c => c with { DiagnosticLogging = true });
            by.Switch("PerformanceDisplay", c => c with { PerformanceDisplay = true });
            by.Switch("ModernInterface", c => c with { ModernInterface = false });
            Check(!LauncherAppearance.Modern);
            by.Save();
            Press(Find<Button>(window, "BrowseGame")); Check(Asked(window).Question == "Game folder");
            Press(Find<Button>(window, "ManageLayers")); Check(Asked(window).Question == "Layers");
        }
        finally { window.Close(); Forget(); LauncherAppearance.Modern = true; }
    }

    private static void Careers()
    {
        var window = Open();
        var store = new ProfileStore(LauncherSettings.DataDirectory, () => { }, () => null, () => "1");
        try
        {
            Go(window, "Profile");
            ((ProfilePage)AdvancedPages(window)[4]).Use(store); Settle();
            var list = Find<ListBox>(window, "CareerProfiles");
            Check(list.Items.Count == 1 && list.SelectedItem is CareerList.Career { Active: true } && Text(window, "PageLead") == "Used for all launches: " + ProfileStore.CurrentCareerName);
            Check(Enabled(window, "CreateProfile") && !Enabled(window, "UseProfile") && !Enabled(window, "DeleteProfile"));
            Press(Find<Button>(window, "CreateProfile"));
            // The next launch's side panel hears of it too: this PC's Steam account may not be the store's.
            Check(list.Items.Count == 2 && Text(window, "PageLead") == "Used for all launches: Second" && Text(window, "Career") != ProfileStore.CurrentCareerName, $"{list.Items.Count}, {Text(window, "PageLead")}, {Text(window, "Career")}");
            // The active career cannot be deleted; another can, once the question is answered.
            list.SelectedItem = list.Items.Cast<CareerList.Career>().Single(career => career.Active); Settle();
            Check(!Enabled(window, "DeleteProfile") && Text(window, "CareerName") == "Second");
            list.SelectedItem = list.Items.Cast<CareerList.Career>().Single(career => !career.Active); Settle();
            Check(!Enabled(window, "DeleteProfile"), "the Steam career is never deleted");
            Press(Find<Button>(window, "UseProfile"));
            Check(store.SelectedId() == ProfileStore.CurrentCareer && Text(window, "Career") == ProfileStore.CurrentCareerName);
            list.SelectedItem = list.Items.Cast<CareerList.Career>().Single(career => career.Name == "Second"); Settle();
            Asked(window).Yes = false;
            Press(Find<Button>(window, "DeleteProfile"));
            Check(list.Items.Count == 2 && Asked(window).Question == "Delete profile Second and its career saves? This cannot be undone.");
            Asked(window).Yes = true;
            Press(Find<Button>(window, "DeleteProfile"));
            Check(list.Items.Count == 1 && store.List().Count() == 1);
            Named(window);
        }
        finally { window.Close(); }
    }

    // The Simple view: a new installation starts in it, and it edits the same choices.
    private static void Views()
    {
        File.Delete(LauncherSettings.WindowPath); Forget();
        var window = new ModernWindow(null, null, null) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
        var answers = new Answers(window) { Yes = false }; window.Dialogs = answers;
        try
        {
            window.Show(); Settle();
            window.Launcher.UseCatalog(Catalog);
            string[] Pages() => [.. Descendants(window).OfType<RadioButton>().Where(button => button.IsVisible).Select(button => (string)button.Content)];
            Check(Text(window, "PageTitle") == "Quick start" && Pages().SequenceEqual(["Quick start"]) && Find<ListBox>(window, "LauncherView").Id() == "simple", string.Join(", ", Pages()));
            var by = new Editor(window);
            // Only what the launch mode uses.
            bool Seen(string name) => Descendants(window).OfType<FrameworkElement>().Any(element => element.Name == name && element.IsVisible);
            Check(!Seen("SessionCar") && !Seen("Opponents") && Seen("Runtime") && Seen("PresetCards"));
            by.Choose("LaunchMode", "Practice", c => c with { LaunchMode = "Practice" });
            Check(Seen("SessionCar") && Seen("VrCockpit") && !Seen("Opponents"));
            by.Choose("LaunchMode", "Race", c => c with { LaunchMode = "Race" });
            Check(Seen("Opponents") && Seen("OpponentCars"));
            by.Choose("Runtime", OpenXrRuntimes.Vdxr, c => c with { Runtime = OpenXrRuntimes.Vdxr });
            by.Edit(() => Pick(window, "PresetCards", GraphicsCatalog.Potato), c => GraphicsCatalog.ApplyPreset(GraphicsCatalog.Potato, c.VrMsaa, c.VrRenderScale) is var next ? c with { GraphicsQuality = next.Quality, VrMsaa = next.Msaa, VrRenderScale = next.Scale } : c);
            by.Type("VrRenderScale", "90", c => c with { VrRenderScale = 90 });
            by.Capture("RecenterKey", Key.F8, ModifierKeys.None, c => c with { RecenterKey = 119 }, "Recenter shortcut changed. Save settings or launch to keep it.");
            by.Switch("HudShow", c => c with { HudShow = false });
            Named(window);

            // Advanced asks first; Cancel changes nothing.
            Pick(window, "LauncherView", "advanced"); Settle();
            Check(answers.Asked == 1 && Text(window, "PageTitle") == "Quick start" && Find<ListBox>(window, "LauncherView").Id() == "simple");
            answers.Yes = true;
            Pick(window, "LauncherView", "advanced"); Settle();
            Check(answers.Asked == 2 && Pages().SequenceEqual(["Session", "Graphics", "Controls", "Settings", "Profile"]) && Text(window, "PageTitle") == "Session" && LauncherSettings.LoadWindow().AdvancedView == true);
            Check(Find<ListBox>(window, "LaunchMode").Id() == "Race" && Shown(window) == by.Expected);
            Go(window, "Graphics");
            Check(Find<ValueSlider>(window, "VrRenderScale").Value == 90 && !Enabled(window, "HudDial"));
            Find<ValueSlider>(window, "VrRenderScale").Value = 95; Settle();
            Pick(window, "LauncherView", "simple"); Settle();
            Check(answers.Asked == 2 && Find<ValueSlider>(window, "VrRenderScale").Value == 95 && LauncherSettings.LoadWindow().AdvancedView == false && Shown(window) == by.Expected with { VrRenderScale = 95 });

            // Back in the Advanced view, on the page it was left on; Seat adjustment goes to its own section.
            Pick(window, "LauncherView", "advanced"); Settle();
            Check(Text(window, "PageTitle") == "Graphics");
            Pick(window, "LauncherView", "simple"); Settle();
            Press(Find<Button>(window, "SeatAdjustment")); Settle();
            Check(Text(window, "PageTitle") == "Controls" && Find<Section>(window, "SeatSection").TranslatePoint(new(), Find<ScrollViewer>(window, "PageScroll")).Y < 40);
            // The narrow rail has a button instead.
            window.Width = 600; Settle();
            Press(Find<Button>(window, "SwitchView"));
            Check(Text(window, "PageTitle") == "Quick start");
            window.Close();
            Check(LauncherSettings.LoadWindow().AdvancedView == false);
        }
        finally { window.Close(); File.Delete(LauncherSettings.WindowPath); Forget(); }
    }

    // ==== Pictures ====

    // Each page from top to bottom, at the widths of the three layouts and at the smallest.
    private static void EveryPage(string output, string game)
    {
        LauncherSettings.Save(LauncherControllerTests.EveryChoice() with { ModernInterface = true, LaunchMode = "Race", VrFieldOfView = 80, HudShow = true });
        foreach (var width in new[] { 1180, 900, 600, 560 })
        {
            var window = Open(game, width);
            window.Launcher.UseCatalog(Catalog); window.Launcher.UseHeadset(SelfTests.Quest3);
            Ready(window);
            foreach (var name in new[] { "Graphics", "Controls", "Settings", "Profile", "QuickStart" })
            {
                if (name == "QuickStart") window.SelectView(false); else Go(window, name);
                Ready(window); Settle();
                Check(Overflowing(window) is var cut && cut.Length == 0, $"{name} at {width}: {string.Join(", ", cut)}");
                Check(Find<ScrollViewer>(window, "PageScroll").ScrollableWidth == 0);
                if (width == 560) continue;
                foreach (var palette in width == 1180 ? Enum.GetValues<Palette>() : [Palette.Dark]) Sheet(window, output, $"{name.ToLowerInvariant()}-{width}", palette);
                if (width == 1180) Picture(window, output, "window-" + name.ToLowerInvariant(), Palette.Dark);
            }
            window.SelectView(true);
            window.Close();
        }
        Forget();
    }

    // The whole page, also what the window would scroll to.
    private static void Sheet(ModernWindow window, string output, string name, Palette palette)
    {
        Themes.Show(Application.Current, palette);
        Settle();
        var page = Find<Grid>(window, "PageMargin");
        Find<ScrollViewer>(window, "PageScroll").ScrollToTop(); Settle();
        var corner = VisualTreeHelper.GetOffset(page);
        var size = new Size(page.ActualWidth + corner.X * 2, page.ActualHeight + corner.Y * 2);
        var paper = new DrawingVisual();
        using (var sheet = paper.RenderOpen()) sheet.DrawRectangle((Brush)Application.Current.Resources["Bg"], null, new Rect(size));
        Save([paper, page], size, VisualTreeHelper.GetDpi(page).DpiScaleX, output, name, palette);
    }
}
