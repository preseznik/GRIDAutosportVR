using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;

namespace GRIDAutosportVR;

// GRIDAutosportVR.exe --self-test [OUTPUT]. No game, headset or Steam is started (cmd.exe stands in for
// the launcher's supervisor and probe) and the player's own settings are untouched (all files go to OUTPUT\data). The window is shown off-screen
// without activation only to render tab previews to OUTPUT\launcher-*.png.
internal static class SelfTests
{
    private static int failures;

    public static int Run(string? output)
    {
        output = Path.GetFullPath(output ?? Path.Combine(AppContext.BaseDirectory, "selftest"));
        var data = Path.Combine(output, "data");
        if (Directory.Exists(data)) Directory.Delete(data, true);
        Directory.CreateDirectory(data);
        LauncherSettings.UseDataDirectory(data);
        GraphicsPresetTests.UseFixture(data);
        MainForm.SelfTesting = true;
        try
        {
            SharedCore(data);
            Settings(data);
            Window();
            InstallationRules();
            RenderScale();
            Sessions();
            LauncherControllerTests.Run(data, FakeGame("controller-library"), (condition, detail) => Check(condition, detail));
            ApplicationConfiguration.Initialize();
            Application.SetColorMode(SystemColorMode.System);
            LauncherControllerTests.ClassicKeepsEveryChoice((condition, detail) => Check(condition, detail));
            DrivingControlsTests.Run(data, (condition, detail) => Check(condition, detail));
            CockpitTexturePackTests.Run(data, (condition, detail) => Check(condition, detail));
            DataCleanupTests.Run(data, (condition, detail) => Check(condition, detail));
            var cars = CarList.Text().Split("\r\n");
            Check(cars[0] == $"GRID Autosport VR car list: {RaceSession.Cars.Count} cars" && cars.Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"  [a-z0-9]{3}   ")) == RaceSession.Cars.Count,
                "CARS.txt lists every car once");
            Check(cars.Any(l => l.StartsWith("Alfa Romeo 4C ", StringComparison.Ordinal) && l.Contains("  a4p   Street", StringComparison.Ordinal) && l.EndsWith("  a4p.dds", StringComparison.Ordinal)) &&
                  cars.Any(l => l.StartsWith("BMW 320 TC ", StringComparison.Ordinal) && l.EndsWith("  (original kept)", StringComparison.Ordinal)), "CARS.txt rows: name, code, discipline, pack texture");
            VrLayerTests.Run(data, output, (condition, detail) => Check(condition, detail));
            GraphicsPresetTests.Run(data, output, (condition, detail) => Check(condition, detail));
            ProfileTests.Run(data, (condition, detail) => Check(condition, detail));
            LaunchProgressTests.Run(output, (condition, detail) => Check(condition, detail));
            SimpleViewTests.Run(output, (condition, detail) => Check(condition, detail));
            UpdateTests.Run(output, (condition, detail) => Check(condition, detail));
            Form(output);
            Wpf.ModernWindowTests.Run(output, FakeGame("modern-library"), (condition, detail) => Check(condition, detail));
        }
        catch (Exception error)
        {
            ++failures;
            Console.Error.WriteLine("FAIL (exception): " + error);
        }
        finally { LauncherSettings.UseDataDirectory(null); GraphicsCatalog.UseConfig(null); }
        Console.WriteLine(failures == 0 ? "Self-test passed." : $"Self-test failed: {failures} check(s).");
        return failures == 0 ? 0 : 1;
    }

    // What Core has of its own instead of a UI framework's, and what both assemblies must agree on.
    private static void SharedCore(string data)
    {
        // Every key a shortcut, the seat panel or a binding can use keeps the name it always had.
        foreach (var key in Enumerable.Range(1, 254).Where(k => (RecenterShortcut.ValidKey(k) || SeatKeys.ValidKey(k)) && Enum.IsDefined((Keys)k)))
            Check(VirtualKey.Name(key) == ((Keys)key).ToString(), $"key {key}: {VirtualKey.Name(key)}");
        foreach (var (key, name) in new[] { (VirtualKey.Back, Keys.Back), (VirtualKey.Enter, Keys.Enter), (VirtualKey.Shift, Keys.ShiftKey), (VirtualKey.Control, Keys.ControlKey), (VirtualKey.Menu, Keys.Menu),
            (VirtualKey.Escape, Keys.Escape), (VirtualKey.PageUp, Keys.PageUp), (VirtualKey.PageDown, Keys.PageDown), (VirtualKey.Left, Keys.Left), (VirtualKey.Up, Keys.Up), (VirtualKey.Right, Keys.Right),
            (VirtualKey.Down, Keys.Down), (VirtualKey.LeftWindows, Keys.LWin), (VirtualKey.RightWindows, Keys.RWin), (VirtualKey.Apps, Keys.Apps), (VirtualKey.LeftShift, Keys.LShiftKey),
            (VirtualKey.RightShift, Keys.RShiftKey), (VirtualKey.Plus, Keys.Oemplus), (VirtualKey.Minus, Keys.OemMinus) }) Check(key == (int)name, name.ToString());
        Check(DrivingControls.KeyInput((int)Keys.A) == "vk_code_0x41" && DrivingControls.KeyInput((int)Keys.LWin) is null && DrivingControls.KeyInput((int)(Keys.A | Keys.Control)) is null &&
              DrivingControls.KeyInput(7) is null && DrivingControls.KeyInput(255) is null);
        // Packaging stamps both files; Help / About and the update check read Core's.
        string? Stamp(System.Reflection.Assembly assembly) => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly)?.InformationalVersion;
        Check(Stamp(typeof(BuildInfo).Assembly) is { Length: > 0 } core && core == Stamp(typeof(Program).Assembly), $"{Stamp(typeof(BuildInfo).Assembly)} / {Stamp(typeof(Program).Assembly)}");
        Check(!typeof(BuildInfo).Assembly.GetReferencedAssemblies().Any(a => a.Name is "System.Windows.Forms" or "PresentationFramework" or "PresentationCore" or "WindowsBase"), "Core has no UI framework");
        // The session supervisor's wheel buttons: each watcher opens and closes its hidden window and reports once.
        var folder = Path.Combine(data, "watch"); Directory.CreateDirectory(folder);
        var button = new DrivingBinding { Action = "Recenter", Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{C262046D-0000-0000-0000-504944564944}", Input = "di_button_3" };
        List<string> records = [];
        void Record(string message) { lock (records) records.Add(message); }
        using (DeviceRecenter.Watch(folder, button, Record)) Thread.Sleep(150);
        using (PanelWheel.Watch(folder, [button with { Action = "Seat panel: Up" }, .. new DrivingBinding?[PanelControls.Count - 1]], Record)) Thread.Sleep(150);
        var native = File.Exists(Path.Combine(AppContext.BaseDirectory, "driving_input.dll"));
        Check(records.Count == 2 && (native ? records[0].StartsWith("Controller recenter: 0 request(s) from Wheel") && records[1] == "Seat panel wheel controls: 0 press(es)."
            : records[0].StartsWith("Controller recenter stopped: ") && records[1].StartsWith("Seat panel wheel controls stopped: ")), string.Join(" | ", records));
        if (!native) Console.WriteLine("Wheel button watch checked without driving_input.dll (not beside the launcher).");
    }

    private static void Settings(string data)
    {
        var file = Path.Combine(data, "settings-test.json");
        Check(LauncherSettings.Load(file) == new Choices(false, true, 100, 121, 0, true)); // New installs: Modern, 100% VR scale, F10, level horizon.
        LauncherSettings.Save(new Choices(RecenterKey: 120, RecenterModifiers: 1, KeepHorizonLevel: false), file);
        Check(LauncherSettings.Load(file) is { RecenterKey: 120, RecenterModifiers: 1, KeepHorizonLevel: false, RecenterDevice: null });
        // Controller / wheel recenter button: saved, reloaded, cleared; axes and keys are refused.
        var padButton = new DrivingBinding { Action = "Recenter", Device = "Xbox controller", DeviceId = "xinput:0", DeviceType = "xinput_pad", Input = "xinput_button_back" };
        var hat = new DrivingBinding { Action = "Recenter", Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{C262046D-0000-0000-0000-504944564944}", Input = "di_dpad_0_up" };
        LauncherSettings.Save(new Choices(RecenterDevice: padButton), file);
        Check(LauncherSettings.Load(file).RecenterDevice == padButton);
        LauncherSettings.Save(new Choices(RecenterDevice: hat), file);
        Check(LauncherSettings.Load(file).RecenterDevice == hat);
        // Flat screen toggle: F6 by default, its own key or none, and a button of its own.
        Check(LauncherSettings.Load(file) is { FlatKey: 117, FlatModifiers: 0, FlatDevice: null });
        var flatButton = padButton with { Action = FlatScreen.Action, Input = "xinput_button_y" };
        LauncherSettings.Save(new Choices(FlatKey: 116, FlatModifiers: 4, FlatDevice: flatButton), file);
        Check(LauncherSettings.Load(file) is { FlatKey: 116, FlatModifiers: 4 } && LauncherSettings.Load(file).FlatDevice == flatButton);
        LauncherSettings.Save(new Choices(FlatKey: 0), file);
        Check(LauncherSettings.Load(file) is { FlatKey: 0, FlatModifiers: 0, FlatDevice: null } && !File.ReadAllText(file).Contains("flatScreenDevice"));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(RecenterKey: 117), file))); // F6 would be both.
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(FlatKey: 0, FlatModifiers: 1), file)));
        foreach (var bad in new[] { "{\"flatScreenKey\": 121}", "{\"flatScreenKey\": 115, \"flatScreenModifiers\": 2}", "{\"flatScreenKey\": \"F6\"}",
                                    "{\"flatScreenDevice\": {\"Action\": \"Recenter\", \"Device\": \"Xbox controller\", \"DeviceId\": \"xinput:0\", \"DeviceType\": \"xinput_pad\", \"Input\": \"xinput_button_y\"}}" })
        {
            File.WriteAllText(file, bad);
            Check(Throws<JsonException>(() => LauncherSettings.Load(file)), bad);
        }
        File.WriteAllText(file, "{\"recenterKey\": 117}"); // Recenter on F6 from an earlier version: the flat screen starts without a key.
        Check(LauncherSettings.Load(file) is { RecenterKey: 117, FlatKey: 0 });
        Check(Throws<IOException>(() => DeviceRecenter.Validate(flatButton)) && Throws<IOException>(() => DeviceRecenter.Validate(padButton, FlatScreen.Action)));
        // VR runtime choice: saved, refused when unknown; Default writes no session file.
        LauncherSettings.Save(new Choices(Runtime: OpenXrRuntimes.SteamVr, SkipIntro: true), file);
        Check(LauncherSettings.Load(file).Runtime == OpenXrRuntimes.SteamVr && LauncherSettings.Load(file).SkipIntro);
        LauncherSettings.Save(new Choices(DiagnosticLogging: true, PerformanceDisplay: true, ClassicColor: true), file);
        Check(LauncherSettings.Load(file).DiagnosticLogging && LauncherSettings.Load(file).PerformanceDisplay && LauncherSettings.Load(file).ClassicColor);
        LauncherSettings.Save(new Choices(TextureFiltering: TextureFilters.Steady), file);
        Check(LauncherSettings.Load(file).TextureFiltering == TextureFilters.Steady);
        // Cockpit light: saved; older settings (nightCockpitLight only) map to Always or Off.
        LauncherSettings.Save(new Choices(CockpitLight: CockpitLights.Always), file);
        Check(LauncherSettings.Load(file).CockpitLight == CockpitLights.Always && File.ReadAllText(file).Contains("\"nightCockpitLight\": true"));
        File.WriteAllText(file, "{\"nightCockpitLight\": false}");
        Check(LauncherSettings.Load(file).CockpitLight == CockpitLights.Off);
        File.WriteAllText(file, "{\"nightCockpitLight\": true}");
        Check(LauncherSettings.Load(file).CockpitLight == CockpitLights.Always);
        Check(new Choices().CockpitLight == CockpitLights.Always && LauncherSettings.Load(Path.Combine(data, "no-such-settings.json")).CockpitLight == CockpitLights.Always);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(CockpitLight: "bright"), file)));
        // Cockpit steering wheel: saved with its rotation; the game's own wheel by default; out-of-range values refused.
        LauncherSettings.Save(new Choices(CockpitWheel: CockpitWheels.HideDriver, WheelRotation: 1080), file);
        Check(LauncherSettings.Load(file) is { CockpitWheel: CockpitWheels.HideDriver, WheelRotation: 1080, RemoveSteeringCorrections: true });
        LauncherSettings.Save(new Choices(RemoveSteeringCorrections: false), file);
        Check(!LauncherSettings.Load(file).RemoveSteeringCorrections && new Choices().RemoveSteeringCorrections);
        // Controller rumble: 300% by default and for settings saved before it existed; saved; 100% passes
        // nothing (the game's own); off-range or off-step values refused.
        Check(new Choices().RumbleStrength == 300 && LauncherSettings.Load(Path.Combine(data, "no-such-settings.json")).RumbleStrength == 300);
        LauncherSettings.Save(new Choices(RumbleStrength: 150), file);
        Check(LauncherSettings.Load(file).RumbleStrength == 150);
        File.WriteAllText(file, "{\"forceFeedbackOverride\": true}");
        Check(LauncherSettings.Load(file).RumbleStrength == 300);
        File.WriteAllText(file, "{\"rumbleStrength\": 1000}");
        Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(RumbleStrength: 50), file)) &&
              Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(RumbleStrength: 410), file)) &&
              Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(RumbleStrength: 155), file)));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(RumbleStrength: 400), null).Contains("-gasvrrumble=400"));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(RumbleStrength: 100), null).Any(a => a.StartsWith("-gasvrrumble")));
        Check(!VrPlaySession.DesktopArguments("0123456789abcdef0123456789abcdef", new Choices(RumbleStrength: 100)).Any(a => a.StartsWith("-gasvrrumble")));
        // Engine and Braking rumble: 40% and 60% by default (also for older settings), saved, 0-100 in 5s.
        Check(new Choices() is { EngineRumble: 40, BrakeRumble: 60, RumbleEffects: true } && !new Choices(EngineRumble: 0, BrakeRumble: 0).RumbleEffects);
        LauncherSettings.Save(new Choices(EngineRumble: 0, BrakeRumble: 85), file);
        Check(LauncherSettings.Load(file) is { EngineRumble: 0, BrakeRumble: 85 });
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(EngineRumble: 101), file)) &&
              Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(BrakeRumble: 42), file)));
        File.WriteAllText(file, "{\"rumbleStrength\": 200}");
        Check(LauncherSettings.Load(file) is { EngineRumble: 40, BrakeRumble: 60 });
        File.WriteAllText(file, "{\"engineRumble\": -5}");
        Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null, rumbleFx: "-gasvrrumblefx=40,60,20799,session").Contains("-gasvrrumblefx=40,60,20799,session"));
        Check(VrPlaySession.DesktopArguments("0123456789abcdef0123456789abcdef", new Choices(), rumbleFx: "-gasvrrumblefx=0,60,5555,own").Contains("-gasvrrumblefx=0,60,5555,own"));
        // Settings saved before 0.2.15 have no removeSteeringCorrections: the corrections are removed.
        File.WriteAllText(file, "{\"cockpitWheel\": \"follow\"}");
        Check(LauncherSettings.Load(file).RemoveSteeringCorrections);
        Check(new Choices() is { CockpitWheel: CockpitWheels.Game, WheelRotation: 900 } &&
              LauncherSettings.Load(Path.Combine(data, "no-such-settings.json")).CockpitWheel == CockpitWheels.Game);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(CockpitWheel: "spin"), file)));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(CockpitWheel: CockpitWheels.Follow, WheelRotation: 90), file)));
        File.WriteAllText(file, "{\"wheelRotation\": 5000}");
        Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        LauncherSettings.Save(new Choices(), file);
        Check(!LauncherSettings.Load(file).DiagnosticLogging && !LauncherSettings.Load(file).PerformanceDisplay);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(Runtime: "Oculus"), file)));
        // Launcher force feedback: saved, and refused outside strength 0-100, weight 1-100, vibration 0-100.
        var ffb = new Choices(ForceFeedbackOverride: true, ForceFeedbackStrength: 80, ForceFeedbackWeight: 40, ForceFeedbackVibration: 0);
        LauncherSettings.Save(ffb, file);
        Check(LauncherSettings.Load(file) == ffb);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(ForceFeedbackWeight: 0), file)));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(ForceFeedbackStrength: 101), file)));
        Check(OpenXrRuntimes.Problem("Oculus") is not null && OpenXrRuntimes.Problem(OpenXrRuntimes.Default) is null && OpenXrRuntimes.Manifest(OpenXrRuntimes.Default) is null);
        var runtimeSession = Path.Combine(data, "runtime-session"); Directory.CreateDirectory(runtimeSession);
        OpenXrRuntimes.WriteSessionChoice(runtimeSession, OpenXrRuntimes.Default);
        Check(!File.Exists(Path.Combine(runtimeSession, OpenXrRuntimes.SessionFile)));
        foreach (var choice in new[] { OpenXrRuntimes.Vdxr, OpenXrRuntimes.SteamVr })
        {
            if (OpenXrRuntimes.Problem(choice) is not null) continue; // Not installed on this PC.
            OpenXrRuntimes.WriteSessionChoice(runtimeSession, choice);
            var lines = File.ReadAllLines(Path.Combine(runtimeSession, OpenXrRuntimes.SessionFile));
            Check(lines.Length == 2 && lines[0] == choice && lines[1] == OpenXrRuntimes.Manifest(choice), choice);
            var probeExe = Path.Combine(runtimeSession, "probe.exe"); File.WriteAllText(probeExe, "");
            Check(Installation.ProbeStartInfo(probeExe, false, "x.log", choice).Environment["XR_RUNTIME_JSON"] == OpenXrRuntimes.Manifest(choice), choice + " probe");
        }
        OpenXrRuntimes.WriteSessionChoice(runtimeSession, OpenXrRuntimes.Default);
        Check(!File.Exists(Path.Combine(runtimeSession, OpenXrRuntimes.SessionFile)), "Default removes an earlier choice");
        LauncherSettings.Save(new Choices(), file);
        Check(LauncherSettings.Load(file).RecenterDevice is null && !File.ReadAllText(file).Contains("recenterDevice"));
        Check(!LauncherSettings.Load(file).NewCockpitTextures);
        // Seat adjustments: the file shared with the renderer (bridge/seat.cpp).
        var seats = Path.Combine(data, "seat-test.txt");
        Check(SeatAdjustments.Load(seats).Count == 0);
        SeatAdjustments.Set("sls", new SeatOffset(15, -20, 35), seats);
        SeatAdjustments.Set("foc", new SeatOffset(0, 500, -500), seats);
        Check(SeatAdjustments.Load(seats) is { Count: 2 } loadedSeats && loadedSeats["sls"] == new SeatOffset(15, -20, 35) && loadedSeats["foc"] == new SeatOffset(0, 500, -500));
        Check(File.ReadAllText(seats) == "# GRID Autosport VR seat adjustments: car right up forward (millimetres)\nfoc 0 500 -500\nsls 15 -20 35\n");
        SeatAdjustments.Set("sls", default, seats);
        Check(!SeatAdjustments.Load(seats).ContainsKey("sls"));
        File.WriteAllText(seats, "# comment\nBAD 1 2 3\nab 1 2 3\nr8l 900 -900 1\nvip x 1 2\n177 1 2\n");
        Check(SeatAdjustments.Load(seats) is { Count: 1 } clamped && clamped["r8l"] == new SeatOffset(500, -500, 1));
        Check(Throws<ArgumentException>(() => SeatAdjustments.Save(new Dictionary<string, SeatOffset> { ["sls"] = new(501, 0, 0) }, seats)));
        // Seat keys: five distinct single keys; the panel's own Enter / Esc / Backspace and modifiers are refused.
        Check(SeatKeys.Parse(SeatKeys.Default).SequenceEqual([9, 38, 40, 37, 39, 0, 0, 189, 187, 72]));
        Check(!SeatKeys.TryParse("9,38,40,37", out _) && !SeatKeys.TryParse("9,38,40,37,37", out _) && !SeatKeys.TryParse("13,38,40,37,39", out _) &&
              !SeatKeys.TryParse("9,38,40,37,16", out _) && !SeatKeys.TryParse("9,38,40,37,x", out _));
        Check(SeatKeys.TryParse("73,33,34,74,76", out var custom) && SeatKeys.Format(custom) == "73,33,34,74,76,0,0,189,187,72"); // 0.2.9 and earlier: five keys
        LauncherSettings.Save(new Choices(SeatKeys: "73,33,34,74,76"), file);
        Check(LauncherSettings.Load(file).SeatKeys == "73,33,34,74,76,0,0,189,187,72");
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(SeatKeys: "73,33,34,74,76"), null).Contains("-gasvrseatkeys=73,33,34,74,76"));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(SeatKeys: "9,9,9,9,9"), file)));
        // Panel keys: ten, the last five optional (0); punctuation allowed; duplicates refused.
        Check(SeatKeys.TryParse("9,38,40,37,39,90,88,0,0,0", out var optional) && optional[7] == 0 &&
              !SeatKeys.TryParse("0,38,40,37,39,0,0,189,187,72", out _) && !SeatKeys.TryParse("9,38,40,37,39,72,0,189,187,72", out _) &&
              SeatKeys.TryParse("9,38,40,37,39,219,221,189,187,72", out _));
        // Panel controller buttons: one per action, none allowed, no button twice; one hex mask each for the bridge.
        Check(PanelPad.Parse(PanelPad.Default).Length == PanelControls.Count && PanelPad.Argument(PanelPad.Default) == "-gasvrpanelpad=40,1,2,4,8,100,200,10000,20000,4000,1000,2000,8000");
        Check(PanelPad.TryParse("ls,up,down,left,right,none,none,lt,rt,x,a,b,none", out _) && !PanelPad.TryParse("ls,up,down,left,right,lb,lb,lt,rt,x,a,b,y", out _) &&
              !PanelPad.TryParse("ls,up", out _) && !PanelPad.TryParse("ls,up,down,left,right,lb,rb,lt,rt,x,a,b,zz", out _));
        // Panel wheel buttons: a binding or null per action, "" for none; validated; held actions as a mask.
        var wheelId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}";
        var wheelType = "{C262046D-0000-0000-0000-504944564944}";
        var wheelBindings = new DrivingBinding?[PanelControls.Count];
        wheelBindings[1] = new DrivingBinding { Action = "Seat panel: Up", Device = "G29", DeviceId = wheelId, DeviceType = wheelType, Input = "di_dpad_0_up" };
        wheelBindings[10] = new DrivingBinding { Action = "Seat panel: Save and close", Device = "G29", DeviceId = wheelId, DeviceType = wheelType, Input = "di_button_3" };
        var wheelJson = PanelWheel.Format(wheelBindings);
        Check(PanelWheel.Format(new DrivingBinding?[PanelControls.Count]) == "" && !PanelWheel.Any("") && PanelWheel.Any(wheelJson) &&
              PanelWheel.Parse(wheelJson)[10] == wheelBindings[10] && PanelWheel.Parse(wheelJson)[0] is null);
        Check(PanelWheel.Held(wheelBindings, b => b.Input == "di_button_3") == 1 << 10 && PanelWheel.Held(wheelBindings, _ => true) == (1 << 1 | 1 << 10));
        Check(Throws<System.Text.Json.JsonException>(() => PanelWheel.Parse("[null]")) &&
              Throws<System.Text.Json.JsonException>(() => PanelWheel.Parse(PanelWheel.Format([.. wheelBindings[..12], wheelBindings[1]! with { Input = "di_axis_x" }]))));
        var panelChoices = new Choices(PanelPad: "ls,up,down,left,right,none,none,lt,rt,x,a,b,none", PanelWheel: wheelJson, SeatKeys: "9,38,40,37,39,90,88,0,0,0");
        LauncherSettings.Save(panelChoices, file);
        Check(LauncherSettings.Load(file) == panelChoices);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(PanelPad: "ls,ls,down,left,right,lb,rb,lt,rt,x,a,b,y"), file)));
        var panelArguments = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", panelChoices, null);
        Check(panelArguments.Contains("-gasvrpanelwheel=1") && panelArguments.Contains("-gasvrseatkeys=9,38,40,37,39,90,88,0,0,0") &&
              panelArguments.Contains("-gasvrpanelpad=40,1,2,4,8,0,0,10000,20000,4000,1000,2000,0"));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null).Contains("-gasvrpanelwheel=1"));
        LauncherSettings.Save(new Choices(), file);
        LauncherSettings.Save(new Choices(NewCockpitTextures: true), file);
        Check(LauncherSettings.Load(file).NewCockpitTextures);
        Check(Throws<IOException>(() => DeviceRecenter.Validate(padButton with { Input = "xinput_left_trigger" })));
        Check(Throws<IOException>(() => DeviceRecenter.Validate(padButton with { Action = "Gear Up" })));
        var edge = new RecenterEdge();
        Check(!edge.Update(true, true) && !edge.Update(true, false) && edge.Update(true, true) && !edge.Update(true, true) &&
              !edge.Update(false, false) && !edge.Update(true, true));
        File.WriteAllText(file, "{\"recenterKey\": 115, \"recenterModifiers\": 2}"); // Alt+F4 stays the system's.
        Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        LauncherSettings.Save(new Choices(false, true, 175), file);
        Check(LauncherSettings.Load(file).VrRenderScale == 175);
        File.WriteAllText(file, "{\"vrRenderScale\": 40}");
        Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        LauncherSettings.Save(new Choices(VrFieldOfView: 65, VrFieldOfViewCrop: FieldOfView.Vertical), file);
        Check(LauncherSettings.Load(file) is { VrFieldOfView: 65, VrFieldOfViewCrop: FieldOfView.Vertical });
        foreach (var bad in new[] { "{\"vrFieldOfView\": 9}", "{\"vrFieldOfView\": 101}", "{\"vrFieldOfViewCrop\": \"sides\"}" })
        {
            File.WriteAllText(file, bad);
            Check(Throws<JsonException>(() => LauncherSettings.Load(file)), bad);
        }
        File.WriteAllText(file, "{}");
        Check(LauncherSettings.Load(file) is { VrFieldOfView: 100, VrFieldOfViewCrop: FieldOfView.All });
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(VrFieldOfView: 5), file)));
        LauncherSettings.Save(new Choices(true, false), file);
        Check(LauncherSettings.Load(file) == new Choices(true, false));
        File.WriteAllText(file, "{\"hudFollowView\": true, \"other\": 7}");
        Check(LauncherSettings.Load(file) == new Choices(true, false)); // Pre-launcher-port files start Classic.
        LauncherSettings.Save(new Choices(false, true), file);
        var saved = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Check(saved["other"]!.GetValue<int>() == 7 && !saved["hudFollowView"]!.GetValue<bool>() && saved["modernInterface"]!.GetValue<bool>());
        File.WriteAllText(file, "{\"hudFollowView\": \"yes\"}");
        Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        Check(!Directory.EnumerateFiles(data, "*.tmp").Any());
        // Practice / Race choices: Normal by default, validated on load and save.
        Check(new Choices() is { LaunchMode: "Normal", Car: "sls", Track: "cities/san_francisco/route_0", Laps: 3, Opponents: 7, OpponentCars: "same", TimeOfDay: "day" });
        var race = new Choices(LaunchMode: "Race", Car: "pag", Track: "circuits/bathurst/route_1", Laps: 20, Opponents: 11, OpponentCars: "class", TimeOfDay: "night");
        LauncherSettings.Save(race, file);
        Check(LauncherSettings.Load(file) == race);
        // VR HUD: everything shown at 1 m by default; parts and distance round-trip and are validated.
        Check(new Choices() is { HudShow: true, HudDial: true, HudMinimap: true, HudCounters: true, HudPositions: true, HudDistance: 1m, ScreenDistance: 1.5m } && new Choices().HudParts == 31);
        var hudChoices = new Choices(HudShow: true, HudDial: false, HudMinimap: true, HudCounters: false, HudPositions: true, HudDistance: 7.5m, ScreenDistance: 5.5m, Intro3D: true);
        Check(hudChoices.HudParts == 1 + 4 + 16 && (new Choices(HudShow: false)).HudParts == 30);
        LauncherSettings.Save(hudChoices, file);
        Check(LauncherSettings.Load(file) == hudChoices);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(HudDistance: 1.23m), file)));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(ScreenDistance: 7m), file)));
        // HUD placement: distance from 0.4 m in 0.1 m steps, size, height and sideways round-trip and are validated.
        var placed = new Choices(HudDistance: 0.7m, HudSize: 35, HudRight: -12, HudUp: -25);
        LauncherSettings.Save(placed, file);
        Check(LauncherSettings.Load(file) == placed && placed.Hud == new HudPlacement(0.7m, 35, -12, -25));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(HudSize: 33), file)) &&
              Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(HudUp: 65), file)) &&
              Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(HudDistance: 0.1m), file)));
        // hud-placement.txt, shared with the seat panel: written with the launcher's own settings and
        // read in their place; a test settings file neither writes nor reads it.
        Check(!File.Exists(HudPlacementFile.FilePath));
        LauncherSettings.Save(placed);
        Check(File.ReadAllLines(HudPlacementFile.FilePath).Last() == "70 35 -12 -25" && LauncherSettings.Load().Hud == placed.Hud);
        File.WriteAllText(HudPlacementFile.FilePath, "# saved in the cockpit\n120 60 5 -30\n");
        Check(LauncherSettings.Load().Hud == new HudPlacement(1.2m, 60, 5, -30) && LauncherSettings.Load(file).Hud == placed.Hud);
        File.WriteAllText(HudPlacementFile.FilePath, "47 62 0 0\n");
        Check(HudPlacementFile.Read() == new HudPlacement(0.45m, 60, 0, 0)); // rounded to the launcher's steps
        foreach (var unusable in new[] { "10 100 0 0", "100 100 0 70", "100 250 0 0", "100 100", "a b c d", "" })
        {
            File.WriteAllText(HudPlacementFile.FilePath, unusable);
            Check(HudPlacementFile.Read() is null && LauncherSettings.Load().Hud == placed.Hud, unusable);
        }
        File.Delete(HudPlacementFile.FilePath);
        File.Delete(LauncherSettings.SettingsPath);
        foreach (var bad in new[] { "{\"hudDistance\": 0.1}", "{\"hudSize\": 5}", "{\"hudSize\": 205}", "{\"hudUp\": 61}", "{\"hudRight\": -101}", "{\"hudRight\": 1.5}", "{\"hudDistance\": 20.5}", "{\"hudDistance\": 2.23}", "{\"hudDistance\": \"2\"}", "{\"hudShow\": 1}", "{\"screenDistance\": 1}", "{\"screenDistance\": 6.5}", "{\"screenDistance\": 2.2}", "{\"intro3d\": \"yes\"}", "{\"skipIntro\": 1}", "{\"forceFeedbackOverride\": 1}", "{\"forceFeedbackWeight\": 0}", "{\"forceFeedbackStrength\": -1}", "{\"forceFeedbackVibration\": 101}", "{\"forceFeedbackStrength\": 50.5}" })
        {
            File.WriteAllText(file, bad);
            Check(Throws<JsonException>(() => LauncherSettings.Load(file)));
        }
        Check(new Choices().VrCockpit); // Practice / Race start in the cockpit by default.
        LauncherSettings.Save(race with { VrCockpit = false }, file);
        Check(!LauncherSettings.Load(file).VrCockpit);
        foreach (var bad in new[] { "{\"vrCockpit\": 1}", "{\"launchMode\": \"Online\"}", "{\"car\": \"../x\"}", "{\"track\": \"p2p/okutama/route_0\"}", "{\"laps\": 0}",
                                    "{\"opponents\": 12}", "{\"opponentCars\": \"any\"}", "{\"timeOfDay\": \"dusk\"}", "{\"timeOfDay\": true}", "{\"track\": \"cities/chicago/route_0 -benchmark x\"}" })
        {
            File.WriteAllText(file, bad);
            Check(Throws<JsonException>(() => LauncherSettings.Load(file)), bad);
        }
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(Car: "a b"), file)));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(TimeOfDay: "Night"), file)));
        // Launcher -> Difficulty: off by default with the game's own defaults; every choice round-trips and is validated.
        Check(new Choices() is { LauncherDifficulty: false, Transmission: "automatic", Abs: true, TractionControl: true, StabilityControl: false,
                                 CorneringAssist: false, SteeringAssist: false, FullDamage: true, AiDifficulty: 2, Flashbacks: 5 });
        var hard = new Choices(LauncherDifficulty: true, Transmission: "clutch-h", Abs: false, TractionControl: false, StabilityControl: true,
                               CorneringAssist: true, SteeringAssist: true, FullDamage: false, AiDifficulty: 4, Flashbacks: 6);
        LauncherSettings.Save(hard, file);
        Check(LauncherSettings.Load(file) == hard);
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(AiDifficulty: 5), file)));
        Check(Throws<ArgumentException>(() => LauncherSettings.Save(new Choices(Transmission: "cvt"), file)));
        foreach (var bad in new[] { "{\"transmission\": \"cvt\"}", "{\"aiDifficulty\": 5}", "{\"aiDifficulty\": -1}", "{\"flashbacks\": 7}", "{\"abs\": 1}", "{\"launcherDifficulty\": \"yes\"}" })
        {
            File.WriteAllText(file, bad);
            Check(Throws<JsonException>(() => LauncherSettings.Load(file)), bad);
        }
        Check(Difficulty.Argument(new Choices()) is null && Difficulty.Argument(hard) == "-gasvrdifficulty=0,0,1,1,1,0,4,3,6");
        Check(Difficulty.Argument(new Choices(LauncherDifficulty: true)) == "-gasvrdifficulty=1,1,0,0,0,1,2,0,5");
        Check(Difficulty.Summary(hard) == "manual with clutch, h-pattern shifter, AI very hard" && Difficulty.Summary(new Choices()) == "the game's difficulty");
        File.Delete(file);
    }

    private static void Window()
    {
        var window = new LauncherWindow().WithCollapsed(["Headset check", "VR HUD", "Bad|title", ""]);
        Check(window.CollapsedSections == "Headset check|VR HUD");
        Check(window.Collapsed().SetEquals(["Headset check", "VR HUD"]));
        Check(window.WithCollapsed([]).CollapsedSections is null);
        Check(!new LauncherWindow(100, 100).Valid && new LauncherWindow().Valid);
        LauncherSettings.SaveWindow(window with { Width = 1000, Maximized = true });
        var loaded = LauncherSettings.LoadWindow();
        Check(loaded.Width == 1000 && loaded.Maximized && loaded.CollapsedSections == "Headset check|VR HUD");
        File.WriteAllText(LauncherSettings.WindowPath, "not json");
        Check(LauncherSettings.LoadWindow() == new LauncherWindow());
        File.Delete(LauncherSettings.WindowPath);
    }

    private static void InstallationRules()
    {
        Check(!Installation.GameExists(null) && !Installation.GameExists("relative\\folder") && !Installation.SessionPending(null));
        Check(Installation.VrLaunchProblem(null, null, null)!.Contains("GRID Autosport folder"));
        Check(Installation.ProbeError(0) is null && Installation.ProbeError(2)!.Contains("headset") && Installation.ProbeError(124)!.Contains("timed out"));
        var start = Installation.VrStartInfo(@"C:\Games\GRID Autosport");
        Check(start.ArgumentList.SequenceEqual(["--play-vr", "--game-dir", @"C:\Games\GRID Autosport"]) && start.FileName.EndsWith("GRIDAutosportVR.exe"));
        Check(Throws<FileNotFoundException>(() => Installation.ProbeStartInfo(null, false, "x.log")));
        // Installer checks on a fake Steam library: install needs the game; a staged session blocks both.
        var library = Path.Combine(LauncherSettings.DataDirectory, "fake-library");
        var game = Path.Combine(library, "steamapps", "common", "GRID Autosport");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_255220.acf"), "\"appid\" \"255220\"\n\"installdir\" \"GRID Autosport\"\n");
        Check(Program.InstallProblem(true, library)!.Contains("has no GRIDAutosport.exe") && Program.InstallProblem(false, library) is null);
        // A copy that is not the current Steam build (no GRIDAutosport_avx.exe), and one outside a Steam library.
        var other = Path.Combine(LauncherSettings.DataDirectory, "other-copy");
        Directory.CreateDirectory(other);
        File.WriteAllBytes(Path.Combine(other, "GRIDAutosport.exe"), [0]);
        Check(Installation.FolderProblem(other).Contains("does not support") && Installation.VrLaunchProblem(other, null, null)!.Contains("2014") &&
              GameBuilds.Detect(other) is null && !Installation.GameExists(other));
        File.WriteAllBytes(Path.Combine(other, "GRIDAutosport_avx.exe"), [0]);
        Check(Installation.FolderProblem(other, []) is var outside && outside.Contains("not in a Steam library") && outside.Contains("install GRID Autosport in Steam") &&
              Program.InstallProblem(true, other)!.Contains("not in a Steam library"));
        File.WriteAllBytes(Path.Combine(game, "GRIDAutosport.exe"), [0]);
        Check(Program.InstallProblem(true, game) is null && Program.InstallProblem(false, game) is null);
        // Steam's own copy found in a library: the player is pointed to it.
        Check(Installation.FolderProblem(other, [library]).EndsWith("Steam's GRID Autosport is in " + game + ": choose that folder."));
        Directory.Delete(other, true);
        // Each way a Steam-version folder can fail to be Steam's installation names its reason.
        string SteamCopy(string name, string? manifest, string folder = Installation.GameName)
        {
            var copy = Path.Combine(LauncherSettings.DataDirectory, name, "steamapps", "common", folder);
            Directory.CreateDirectory(copy);
            File.WriteAllBytes(Path.Combine(copy, "GRIDAutosport.exe"), [0]);
            File.WriteAllBytes(Path.Combine(copy, "GRIDAutosport_avx.exe"), [0]);
            if (manifest is not null) File.WriteAllText(Path.Combine(LauncherSettings.DataDirectory, name, "steamapps", "appmanifest_255220.acf"), manifest);
            return copy;
        }
        var unrecorded = SteamCopy("fake-unrecorded", null);
        Check(Installation.FolderProblem(unrecorded, []) is var unlisted && unlisted.Contains("has no appmanifest_255220.acf") && unlisted.Contains("Settings → Storage"));
        var wrongApp = SteamCopy("fake-wrong-app", "\"appid\"\t\t\"1\"\r\n\"installdir\"\t\t\"GRID Autosport\"\r\n");
        Check(Installation.FolderProblem(wrongApp, []).Contains("is not Steam's record of GRID Autosport") && !Installation.GameExists(wrongApp));
        var renamed = SteamCopy("fake-renamed", "\"AppID\"\t\t\"255220\"\r\n\"installdir\"\t\t\"GRID Autosport\"\r\n", "GRID Autosport VR");
        Check(Installation.FolderProblem(renamed, []) is var rename && rename.Contains("named \"GRID Autosport VR\"") && rename.EndsWith("Rename it back to \"GRID Autosport\"."));
        var original = SteamCopy("fake-renamed", null);
        Check(Installation.FolderProblem(renamed, [Path.Combine(LauncherSettings.DataDirectory, "fake-renamed")]) is var copied &&
              copied.Contains("This is a copy") && copied.EndsWith("Choose " + original + "."));
        // Steam's .acf keys are not case-sensitive ("AppID").
        Check(Installation.GameExists(original) && !Installation.GameExists(renamed));
        foreach (var name in new[] { "fake-unrecorded", "fake-wrong-app", "fake-renamed" }) Directory.Delete(Path.Combine(LauncherSettings.DataDirectory, name), true);
        File.WriteAllText(Path.Combine(game, Installation.PlayLease), "{}");
        Check(Program.InstallProblem(true, game)!.Contains("Restore original files") && Program.InstallProblem(false, game)!.Contains("Restore original files"));
        Directory.Delete(library, true);
    }

    private static readonly string[] QuestProbe =
    [
        "architecture=Win32 mode=query", "runtime=VirtualDesktopXR version=1.1.0",
        "headset=Meta Quest 3 position_tracking=1 orientation_tracking=1",
        "eye0=3072x3264 recommended_samples=1", "eye1=3072x3264 recommended_samples=1", "exit_code=0"
    ];
    internal static HeadsetResolution Quest3 => HeadsetResolution.FromProbeLog(QuestProbe)!;

    private static void RenderScale()
    {
        var quest = HeadsetResolution.FromProbeLog(QuestProbe);
        Check(quest == new HeadsetResolution("VirtualDesktopXR 1.1.0", "Meta Quest 3", 3072, 3264));
        Check(HeadsetResolution.FromProbeLog(QuestProbe.Where(l => !l.StartsWith("eye0"))) is null);
        Check(HeadsetResolution.FromProbeLog(["headset=X", "eye0=99999x100"]) is null);
        Check(quest!.LaunchSize(100) == (3072, 3264, 100) && quest.LaunchSize(50) == (1536, 1632, 50));
        // One D3D11 texture holds both eyes: 8192 per eye; 3264 x 2.51 = 8192 is the limit here.
        Check(quest.MaximumRenderScale == 251 && quest.LaunchSize(300) == (7710, 8192, 251));
        Check(quest.Summary(100).Contains("Render: 3072 × 3264 per eye at 100%") && quest.Summary(300).Contains("251% will be used"));
        // VR field of view: a proportionally smaller eye; the crop is raised where the eye would fall below 320 x 180.
        Check(quest.LaunchRender(100) == new EyeRender(3072, 3264, 100, 100, 100) && !quest.LaunchRender(100).Cropped);
        Check(quest.LaunchRender(100, 70, 70) == new EyeRender(2150, 2284, 100, 70, 70) && quest.LaunchRender(100, 100, 50) == new EyeRender(3072, 1632, 100, 100, 50));
        Check(quest.LaunchRender(300, 50, 50) == new EyeRender(3855, 4096, 251, 50, 50));
        Check(quest.LaunchRender(50, 10, 10) == new EyeRender(322, 195, 50, 21, 12));
        Check(quest.Summary(100, 70, 70).Contains("Render: 2150 × 2284 per eye at 100%, field of view 70% wide and 70% high.") && !quest.Summary(100, 70, 70).Contains("will be used"));
        Check(quest.Summary(50, 10, 10).Contains("less than 320 × 180 per eye at this render scale; 21% wide and 12% high will be used"), quest.Summary(50, 10, 10));
        Check(new Choices(VrFieldOfView: 60) is { FieldOfViewX: 60, FieldOfViewY: 60 } &&
              new Choices(VrFieldOfView: 60, VrFieldOfViewCrop: FieldOfView.Vertical) is { FieldOfViewX: 100, FieldOfViewY: 60 });
        var cropped = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), (2150, 2284), fieldOfView: (70, 70));
        Check(cropped.SkipWhile(a => a != "-gasvreyesize=2150x2284").Skip(1).First() == "-gasvrfov=70,70", string.Join(' ', cropped));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null, fieldOfView: (70, 70)).Any(a => a.StartsWith("-gasvrfov")));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), (3072, 3264), fieldOfView: (100, 100)).Any(a => a.StartsWith("-gasvrfov")));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), (3072, 1632), fieldOfView: (100, 50)).Contains("-gasvrfov=100,50"));
        quest.Save();
        Check(HeadsetResolution.Load() == quest);
        File.WriteAllText(HeadsetResolution.StorePath, "{}");
        Check(HeadsetResolution.Load() is null);
        File.Delete(HeadsetResolution.StorePath);
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(HudFollowView: true), (3072, 3264)).SequenceEqual(
            ["-applaunch", "255220", "-gasvrplay=0123456789abcdef0123456789abcdef", "-gasvrmode=openxr", "-gasvrhudfollow=1",
             "-gasvrrecenterkey=121", "-gasvrrecentermods=0", "-gasvrkeephorizon=1", "-gasvrflatkey=117", "-gasvrflatmods=0", "-gasvreyesize=3072x3264", "-gasvrcockpit=1",
             "-gasvrhudparts=31", "-gasvrhuddistance=100", "-gasvrhudsize=100", "-gasvrhudoffset=0,0", "-gasvrscreendistance=150", "-gasvrnightcockpit=2", "-gasvrsteeringcorrections=off", "-gasvrtexturefilter=1", "-gasvrrumble=300", "-gasvrseatkeys=9,38,40,37,39,0,0,189,187,72",
             "-gasvrpanelpad=40,1,2,4,8,100,200,10000,20000,4000,1000,2000,8000"]));
        var hudArguments = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(HudShow: false, HudMinimap: false, HudDistance: 12.5m), null);
        Check(hudArguments.Contains("-gasvrhudparts=26") && hudArguments.Contains("-gasvrhuddistance=1250"));
        var placedArguments = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(HudDistance: 0.6m, HudSize: 40, HudRight: -8, HudUp: -22), null);
        Check(placedArguments.Contains("-gasvrhuddistance=60") && placedArguments.Contains("-gasvrhudsize=40") && placedArguments.Contains("-gasvrhudoffset=-8,-22"));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(ScreenDistance: 4.5m), null).Contains("-gasvrscreendistance=450"));
        Check(!new Choices().Intro3D && !VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null).Contains("-gasvrintro3d=1"));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(Intro3D: true), null).Contains("-gasvrintro3d=1"));
        // Skip intro / logos: off by default, saved, and passed to the bridge only when on.
        Check(!new Choices().SkipIntro && !VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null).Contains("-gasvrskipintro=1"));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(SkipIntro: true), null).Contains("-gasvrskipintro=1"));
        // Settings -> Diagnostics: both off by default, saved, and passed to the bridge only when on.
        Check(!new Choices().DiagnosticLogging && !new Choices().PerformanceDisplay && !new Choices().ClassicColor);
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null).Contains("-gasvrclassiccolor=1"));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(ClassicColor: true), null).Contains("-gasvrclassiccolor=1"));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null).Contains("-gasvrnightcockpit=2"));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(CockpitLight: CockpitLights.Night), null).Contains("-gasvrnightcockpit=1"));
        var gameWheel = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(WheelRotation: 1080), null);
        Check(!gameWheel.Any(a => a.StartsWith("-gasvrwheel")));
        var followWheel = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(CockpitWheel: CockpitWheels.Follow, WheelRotation: 1080), null);
        Check(followWheel.Contains("-gasvrwheelrotation=1080") && !followWheel.Any(a => a.StartsWith("-gasvrwheeldriver")));
        var hiddenDriver = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(CockpitWheel: CockpitWheels.HideDriver), null);
        Check(hiddenDriver.Contains("-gasvrwheelrotation=900") && hiddenDriver.Contains("-gasvrwheeldriver=hide"));
        Check(gameWheel.Contains("-gasvrsteeringcorrections=off") && hiddenDriver.Contains("-gasvrsteeringcorrections=off"));
        var shaking = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(RemoveSteeringCorrections: false), null);
        Check(!shaking.Any(a => a.StartsWith("-gasvrsteeringcorrections")));
        var steadyGame = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null);
        Check(steadyGame.Contains("-gasvrsteeringcorrections=off") && !steadyGame.Any(a => a.StartsWith("-gasvrwheel")));
        var steadyFollow = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(CockpitWheel: CockpitWheels.Follow, RemoveSteeringCorrections: true), null);
        Check(steadyFollow.Contains("-gasvrsteeringcorrections=off") && steadyFollow.Contains("-gasvrwheelrotation=900"));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(CockpitLight: CockpitLights.Off), null).Any(a => a.StartsWith("-gasvrnightcockpit")));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(CockpitLight: CockpitLights.Always), null).Contains("-gasvrnightcockpit=2"));
        // Texture filtering: 16x by default; Game passes nothing.
        Check(new Choices().TextureFiltering == TextureFilters.Sharp && quietFilter("-gasvrtexturefilter=1", new Choices()) &&
              quietFilter("-gasvrtexturefilter=2", new Choices(TextureFiltering: TextureFilters.Steady)) &&
              !VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(TextureFiltering: TextureFilters.Game), null).Any(a => a.StartsWith("-gasvrtexturefilter", StringComparison.Ordinal)));
        static bool quietFilter(string argument, Choices choices) => VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", choices, null).Contains(argument);
        var quiet = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(), null);
        Check(!quiet.Contains("-gasvrdiagnostics=1") && !quiet.Contains("-gasvrperformance=1"));
        var diagnostic = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(DiagnosticLogging: true, PerformanceDisplay: true), null);
        Check(diagnostic.Contains("-gasvrdiagnostics=1") && diagnostic.Contains("-gasvrperformance=1") && !diagnostic.Contains("-gasvrperfdump=1"));
        var summary = VrPlaySession.SystemSummary(new Choices(HudDistance: 1.5m, PerformanceDisplay: true), []);
        Check(summary.StartsWith("Diagnostics: GRID Autosport VR ", StringComparison.Ordinal) && summary.Contains("HUD fixed at 1.5 m") && summary.Contains("performance display on"));
        // Force feedback: no argument when off or at 100/100/100 (the game's own force); otherwise S,W,V.
        Check(!new Choices().ForceFeedbackOverride && !VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(ForceFeedbackStrength: 50), null).Any(a => a.StartsWith("-gasvrffb")));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(ForceFeedbackOverride: true), null).Any(a => a.StartsWith("-gasvrffb")));
        Check(VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(ForceFeedbackOverride: true, ForceFeedbackStrength: 80, ForceFeedbackWeight: 40, ForceFeedbackVibration: 0), null).Contains("-gasvrffb=80,40,0"));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(VrCockpit: false), null).Contains("-gasvrcockpit=1"));
        var shortcut = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(RecenterKey: 120, RecenterModifiers: 5, KeepHorizonLevel: false), null);
        Check(shortcut.Contains("-gasvrrecenterkey=120") && shortcut.Contains("-gasvrrecentermods=5") && shortcut.Contains("-gasvrkeephorizon=0") && !shortcut.Any(a => a.StartsWith("-gasvreyesize")));
        Check(RecenterShortcut.Label(121, 0) == "F10" && RecenterShortcut.Label(120, 5) == "Ctrl+Shift+F9" && !RecenterShortcut.Valid(115, 2) && !RecenterShortcut.Valid(9, 2));
        var flat = VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(FlatKey: 118, FlatModifiers: 1), null);
        Check(flat.Contains("-gasvrflatkey=118") && flat.Contains("-gasvrflatmods=1"));
        Check(!VrPlaySession.SteamArguments("0123456789abcdef0123456789abcdef", new Choices(FlatKey: 0), null).Any(a => a.StartsWith("-gasvrflat")));
        Check(FlatScreen.Label(117, 0) == "F6" && FlatScreen.Label(0, 0) == "No key" && FlatScreen.Valid(0, 0, 121, 0) && !FlatScreen.Valid(121, 0, 121, 0) &&
              FlatScreen.Valid(121, 1, 121, 0) && !FlatScreen.Valid(115, 2, 121, 0));
    }

    // A fake Steam library with a few cars and routes (and some incomplete ones that must be skipped).
    internal static string FakeGame(string name)
    {
        var library = Path.Combine(LauncherSettings.DataDirectory, name);
        var game = Path.Combine(library, "steamapps", "common", "GRID Autosport");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_255220.acf"), "\"appid\" \"255220\"\n\"installdir\" \"GRID Autosport\"\n");
        File.WriteAllBytes(Path.Combine(game, "GRIDAutosport.exe"), [0]);
        foreach (var (id, liveries) in new[] { ("sls", new[] { "user", "03", "04" }), ("r8l", new[] { "user" }), ("pag", new[] { "user" }), ("zzz", new[] { "user" }), ("nouser", new[] { "01" }) })
        {
            var folder = Path.Combine(game, "cars", "models", id);
            foreach (var livery in liveries) Directory.CreateDirectory(Path.Combine(folder, "livery_" + livery));
            File.WriteAllText(Path.Combine(folder, "cameras.xml"), "<x/>");
        }
        Directory.CreateDirectory(Path.Combine(game, "cars", "models", "nocam", "livery_user"));
        foreach (var route in new[] { "circuits/bathurst/route_1", "circuits/bathurst/route_0", "cities/san_francisco/route_0", "circuits/spa_francorchamps/route_10" })
        {
            var folder = Path.Combine(game, "tracks", "locations", route);
            Directory.CreateDirectory(folder);
            foreach (var file in new[] { "track.jpk", "route_objects.pssg", "progress_track.xml" }) File.WriteAllBytes(Path.Combine(folder, file), [0]);
        }
        // Night: the location's lighting_night.xml and the route's night maps (Spa route 10); Bathurst route 1 has the maps but no night lighting.
        File.WriteAllBytes(Path.Combine(game, "tracks", "locations", "circuits", "spa_francorchamps", "lighting_night.xml"), [0]);
        foreach (var route in new[] { "circuits/spa_francorchamps/route_10", "circuits/bathurst/route_1" })
            foreach (var file in new[] { "sky_night.pssg", "terrain_lm_night.pssg", "buildings_lm_night.pssg", "ambient_sh_night.bin" })
                File.WriteAllBytes(Path.Combine(game, "tracks", "locations", route, file), [0]);
        Directory.CreateDirectory(Path.Combine(game, "tracks", "locations", "cities", "chicago", "route_0")); // Incomplete route.
        Directory.CreateDirectory(Path.Combine(game, "tracks", "locations", "frontend", "frontend_garage", "route_0"));
        return game;
    }

    private static void Sessions()
    {
        var game = FakeGame("session-library");
        var catalog = RaceSession.Load(game);
        Check(catalog.Cars.Select(c => c.Id).Order().SequenceEqual(["pag", "r8l", "sls", "zzz"]));
        Check(catalog.Cars.Single(c => c.Id == "sls") is { Label: "Mercedes-Benz SLS AMG GT3", Class: "Endurance" } sls && sls.ToString() == "Mercedes-Benz SLS AMG GT3 · Endurance");
        Check(catalog.Cars.Single(c => c.Id == "zzz") is { Label: "ZZZ", Class: "Other" });
        Check(catalog.Tracks.Select(t => t.Id).SequenceEqual(["circuits/bathurst/route_0", "circuits/bathurst/route_1", "circuits/spa_francorchamps/route_10", "cities/san_francisco/route_0"]));
        Check(catalog.Tracks[0].Label == "Mount Panorama — route 0" && catalog.Tracks[3].Label == "San Francisco — route 0 (street)");

        XmlElement Parse(byte[] bytes) { var doc = new XmlDocument(); doc.LoadXml(System.Text.Encoding.UTF8.GetString(bytes)); return doc.DocumentElement!; }
        var practice = Parse(RaceSession.SessionXml(new Choices(LaunchMode: "Practice", Laps: 5), catalog, 1));
        var route = (XmlElement)practice.SelectSingleNode("track")!;
        Check(practice.GetAttribute("infinite_loop") == "false" && practice.GetAttribute("skipreplays") == "true" && practice.GetAttribute("cycle_camera") == "false");
        Check(route.GetAttribute("country") == "cities" && route.GetAttribute("name") == "san_francisco" && route.GetAttribute("route") == "route_0" &&
              route.GetAttribute("laps") == "5" && route.GetAttribute("number_cars") == "1");
        var player = (XmlElement)route.SelectSingleNode("car")!;
        Check(player.GetAttribute("name") == "sls" && player.GetAttribute("livery") == "user" && player.GetAttribute("grid") == "0" && player.GetAttribute("ai_driver") == "AmericanaI_1_1");
        // Same car: opponents use the car's other liveries in turn.
        var same = ((XmlElement)Parse(RaceSession.SessionXml(new Choices(LaunchMode: "Race", Opponents: 3), catalog, 1)).SelectSingleNode("track")!);
        var cars = same.SelectNodes("car")!.Cast<XmlElement>().ToArray();
        Check(same.GetAttribute("number_cars") == "4" && cars.Select(c => c.GetAttribute("grid")).SequenceEqual(["0", "1", "2", "3"]));
        Check(cars.All(c => c.GetAttribute("name") == "sls") && cars.Select(c => c.GetAttribute("livery")).SequenceEqual(["user", "03", "04", "03"]));
        Check(cars.Select(c => c.GetAttribute("ai_driver")).Distinct().Count() == 4);
        // Same discipline: other Endurance cars (r8l), repeated; Mixed: every other installed car.
        var sameClass = RaceSession.SessionXml(new Choices(LaunchMode: "Race", Opponents: 4, OpponentCars: "class"), catalog, 7);
        Check(Parse(sameClass).SelectNodes("track/car")!.Cast<XmlElement>().Skip(1).All(c => c.GetAttribute("name") == "r8l"));
        var mixed = Parse(RaceSession.SessionXml(new Choices(LaunchMode: "Race", Opponents: 11, OpponentCars: "mixed"), catalog, 7)).SelectNodes("track/car")!.Cast<XmlElement>().ToArray();
        Check(mixed.Length == 12 && mixed.Skip(1).Select(c => c.GetAttribute("name")).ToHashSet().SetEquals(["pag", "r8l", "zzz"]));
        Check(RaceSession.SessionXml(new Choices(LaunchMode: "Race", OpponentCars: "mixed"), catalog, 7).SequenceEqual(RaceSession.SessionXml(new Choices(LaunchMode: "Race", OpponentCars: "mixed"), catalog, 7)));
        // Other ("zzz") has no discipline: Same discipline falls back to the player's car.
        Check(Parse(RaceSession.SessionXml(new Choices(LaunchMode: "Race", Car: "zzz", Opponents: 2, OpponentCars: "class"), catalog, 1)).SelectNodes("track/car")!.Cast<XmlElement>().All(c => c.GetAttribute("name") == "zzz"));
        Check(Throws<IOException>(() => RaceSession.SessionXml(new Choices(LaunchMode: "Practice", Car: "foc"), catalog, 1)));
        Check(Throws<IOException>(() => RaceSession.SessionXml(new Choices(LaunchMode: "Practice", Track: "cities/chicago/route_0"), catalog, 1)));
        Check(Throws<ArgumentException>(() => RaceSession.SessionXml(new Choices(), catalog, 1)));
        Check(RaceSession.Summary(new Choices(), catalog).StartsWith("Normal"));
        Check(RaceSession.Summary(new Choices(LaunchMode: "Practice", Laps: 1), catalog) == "Practice: Mercedes-Benz SLS AMG GT3 at San Francisco — route 0 (street), 1 lap, solo.");
        Check(RaceSession.Summary(new Choices(LaunchMode: "Race", Opponents: 1, OpponentCars: "class"), catalog).EndsWith("1 AI opponent (same discipline)."));
        // Time of day: night only on a route with a night version; elsewhere Night runs by day and the summary says so.
        Check(catalog.Tracks.Where(t => t.Night).Select(t => t.Id).SequenceEqual(["circuits/spa_francorchamps/route_10"]));
        string Lighting(Choices c) => ((XmlElement)Parse(RaceSession.SessionXml(c, catalog, 1)).SelectSingleNode("track")!).GetAttribute("lighting");
        const string spa = "circuits/spa_francorchamps/route_10";
        Check(Lighting(new Choices(LaunchMode: "Practice", Track: spa)) == "day" && Lighting(new Choices(LaunchMode: "Race", Track: spa, TimeOfDay: "night")) == "night");
        Check(Lighting(new Choices(LaunchMode: "Practice", TimeOfDay: "night")) == "day" && Lighting(new Choices(LaunchMode: "Practice", Track: "circuits/bathurst/route_1", TimeOfDay: "night")) == "day");
        Check(Throws<ArgumentException>(() => RaceSession.SessionXml(new Choices(LaunchMode: "Practice", TimeOfDay: "dusk"), catalog, 1)));
        Check(RaceSession.Summary(new Choices(LaunchMode: "Practice", Track: spa, Laps: 2, TimeOfDay: "night"), catalog) == "Practice: Mercedes-Benz SLS AMG GT3 at Spa-Francorchamps — route 10 at night, 2 laps, solo.");
        Check(RaceSession.Summary(new Choices(LaunchMode: "Practice", Laps: 1, TimeOfDay: "night"), catalog) == "Practice: Mercedes-Benz SLS AMG GT3 at San Francisco — route 0 (street), 1 lap, solo. This route has no night version, so it runs by day.");

        const string id = "0123456789abcdef0123456789abcdef";
        var args = VrPlaySession.SteamArguments(id, new Choices(LaunchMode: "Practice"), null, true);
        Check(args[^2..].SequenceEqual(["-benchmarkAttract", "GASVR_" + id + ".xml"]) && args.Contains("-gasvrplay=" + id));
        Check(!VrPlaySession.SteamArguments(id, new Choices(), null).Contains("-benchmarkAttract"));
        // Difficulty reaches Practice / Race only, in VR and on the desktop.
        var difficult = new Choices(LaunchMode: "Race", LauncherDifficulty: true, Transmission: "manual", AiDifficulty: 3);
        Check(VrPlaySession.SteamArguments(id, difficult, null, true).Contains("-gasvrdifficulty=1,1,0,0,0,1,3,1,5"));
        Check(!VrPlaySession.SteamArguments(id, difficult with { LaunchMode = "Normal" }, null).Any(a => a.StartsWith("-gasvrdifficulty", StringComparison.Ordinal)));
        Check(VrPlaySession.DesktopArguments(id, difficult).Contains("-gasvrdifficulty=1,1,0,0,0,1,3,1,5"));
        Check(!VrPlaySession.DesktopArguments(id, difficult with { LauncherDifficulty = false }).Any(a => a.StartsWith("-gasvrdifficulty", StringComparison.Ordinal)));
        // Practice / Race controller claim: steering devices in order, then an Xbox controller; Normal never.
        var steering = new DrivingControls { Enabled = true, Bindings = [
            new DrivingBinding { Action = "Steer Left", Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{c262046d-0000-0000-0000-504944564944}", Input = "di_x_axis", Calibration = "biDirLower" },
            new DrivingBinding { Action = "Steer Right", Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{c262046d-0000-0000-0000-504944564944}", Input = "di_x_axis", Calibration = "biDirUpper" },
            new DrivingBinding { Action = "Accelerate", Device = "Keyboard", DeviceId = "keyboard", DeviceType = "keyboard", Input = "key_up" }] };
        Check(VrPlaySession.DeviceClaim(steering).SequenceEqual(["{C262046D-0000-0000-0000-504944564944}", "xinput_pad"]));
        Check(VrPlaySession.DeviceClaim(new DrivingControls()).SequenceEqual(["xinput_pad"]));
        Check(VrPlaySession.SteamArguments(id, new Choices(LaunchMode: "Practice"), null, true, ["xinput_pad"]).Contains("-gasvrdevice=xinput_pad"));
        Check(VrPlaySession.SteamArguments(id, new Choices(), null, false, ["xinput_pad"]).Contains("-gasvrdevice=xinput_pad") &&
              !VrPlaySession.SteamArguments(id, new Choices(), null, false, []).Any(a => a.StartsWith("-gasvrdevice")));
        {
            var normal = new DrivingControls { Enabled = true, Bindings = [
                new() { Action = "Gear Up", Device = "Xbox controller", DeviceId = "xinput:0", DeviceType = "xinput_pad", Input = "xinput_button_right_shoulder" },
                new() { Action = "Steer Left", Device = "Wheel", DeviceId = "{11111111-0000-0000-0000-000000000001}", DeviceType = "{C24F046D-0000-0000-0000-504944564944}", Input = "di_x_axis", Calibration = "biDirLower" },
                new() { Action = "Pause", Device = "Keyboard", DeviceId = "keyboard", DeviceType = "keyboard", Input = "vk_code_0x50" }] };
            Check(VrPlaySession.NormalClaim(normal).SequenceEqual(["{C24F046D-0000-0000-0000-504944564944}", "xinput_pad"]) &&
                  VrPlaySession.NormalClaim(new DrivingControls { Enabled = true, Bindings = [normal.Bindings[2]] }).Count == 0 &&
                  VrPlaySession.NormalClaim(new DrivingControls { Enabled = false, Bindings = normal.Bindings }).Count == 0);
        }
        // Desktop Launch with Practice / Race: the session and the claim, none of the headset's choices.
        var desktopArgs = VrPlaySession.DesktopArguments(id, new Choices(LaunchMode: "Practice", ForceFeedbackOverride: true, ForceFeedbackStrength: 80), ["xinput_pad"]);
        Check(desktopArgs.SequenceEqual(["-applaunch", Installation.AppId, "-gasvrplay=" + id, "-gasvrmode=desktop", "-gasvrffb=80,100,100", "-gasvrrumble=300",
            "-benchmarkAttract", "GASVR_" + id + ".xml", "-gasvrdevice=xinput_pad"]));
        Check(!VrPlaySession.DesktopArguments(id, new Choices(LaunchMode: "Race")).Any(a => a.StartsWith("-gasvrdevice") || a.StartsWith("-gasvrffb")));
        Check(!VrPlaySession.EndSession(game, TimeSpan.Zero)); // No game runs from the fake folder.

        // The flow patch: only the pinned stock file is accepted.
        Check(Throws<IOException>(() => PracticeFlow.Guarded(new byte[PracticeFlow.Length])));
        Check(PracticeFlow.Changes.Zip(PracticeFlow.Changes.Skip(1)).All(p => p.First.Offset + p.First.Before.Length / 2 <= p.Second.Offset));
        Check(PracticeFlow.Changes.All(c => c.Before.Length == c.After.Length && c.Before != c.After));
        Directory.Delete(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(game)))!, true);
        InstalledGame(Environment.GetEnvironmentVariable("GASVR_TEST_GAME"));
        Check(GameBuilds.ById(null) == GameBuilds.Steam && GameBuilds.ById("2014") == GameBuilds.Classic2014 && GameBuilds.Detect(null) is null);
        Check(GameBuilds.Steam.ThroughSteam && !GameBuilds.Classic2014.ThroughSteam && GameBuilds.Classic2014.ProcessName == "GRIDAutosport");
        ClassicGame(Environment.GetEnvironmentVariable("GASVR_TEST_CLASSIC"));
        ModifiedCopy();
    }

    // A modified copy: an executable with the Steam build's PE header (link time, image size) and
    // d3d11.dll import, but not its file. Accepted in any folder, untested, started directly and
    // staged as the 2014 build is (d3d11.dll beside the unchanged executable), then restored.
    private static void ModifiedCopy()
    {
        var game = Path.Combine(LauncherSettings.DataDirectory, "modified-copy-test");
        if (Directory.Exists(game)) Directory.Delete(game, true);
        Directory.CreateDirectory(game);
        var target = Path.Combine(game, GameBuilds.Steam.Executable);
        var exe = new byte[GameBuilds.Steam.ImportNameOffset + 64];
        exe[0] = (byte)'M'; exe[1] = (byte)'Z';
        BitConverter.TryWriteBytes(exe.AsSpan(0x3C), 0x80);
        BitConverter.TryWriteBytes(exe.AsSpan(0x80), 0x4550u);
        BitConverter.TryWriteBytes(exe.AsSpan(0x84), (ushort)0x14C);
        BitConverter.TryWriteBytes(exe.AsSpan(0x88), GameBuilds.Steam.PeTimestamp);
        BitConverter.TryWriteBytes(exe.AsSpan(0x98), (ushort)0x10B);
        BitConverter.TryWriteBytes(exe.AsSpan(0x98 + 0x38), GameBuilds.Steam.PeImageSize);
        "d3d11.dll\0"u8.CopyTo(exe.AsSpan(GameBuilds.Steam.ImportNameOffset));
        File.WriteAllBytes(target, exe);
        var hash = GameBuilds.CachedHash(target)!;
        var build = Installation.Build(game);
        Check(build is { Modified: true, Id: "steam-modified", ThroughSteam: false, ProxyBridge: true, Executable: "GRIDAutosport_avx.exe" } &&
              build.StockSha256 == hash && build.RendererFile == @"2014\d3d11.dll" && build.Label == "modified copy of the Steam version", build?.ToString() ?? "no build");
        Check(Installation.GameExists(game) && Installation.UntestedNotice(game)!.Contains("not tested"), "a modified copy is usable, with the untested notice");
        Check(GameBuilds.ById("steam-modified", hash) == build && GameBuilds.ById("steam-modified") == GameBuilds.Steam, "a lease names the copy by its hash");
        var package = Path.Combine(LauncherSettings.DataDirectory, "renderer-test-modified");
        if (Directory.Exists(package)) Directory.Delete(package, true);
        Directory.CreateDirectory(Path.Combine(package, "2014"));
        var bridge = Path.Combine(package, "gasxr.dll");
        File.WriteAllBytes(bridge, [1, 2, 3]);
        var proxy = Installation.RendererFor(build!, bridge);
        File.WriteAllBytes(proxy, [4, 5, 6]);
        Check(Installation.VrLaunchProblem(game, bridge, bridge) is null, Installation.VrLaunchProblem(game, bridge, bridge) ?? "");
        var desktop = Installation.DesktopStartInfo(game);
        Check(desktop.FileName == target && desktop.ArgumentList.Count == 0, "a modified Steam copy outside Steam starts directly");
        var registered = FakeGame("modified-library");
        var registeredExe = Path.Combine(registered, GameBuilds.Steam.Executable);
        File.Copy(target, registeredExe);
        Check(Installation.Build(registered) == build && Installation.VrLaunchProblem(registered, bridge, bridge) is null,
              "a Steam manifest must not change how a modified copy starts in VR");
        var registeredDesktop = Installation.DesktopStartInfo(registered);
        Check(registeredDesktop.FileName == registeredExe && registeredDesktop.ArgumentList.Count == 0,
              "a modified Steam copy inside a registered library starts directly on desktop");
        Directory.Delete(Path.Combine(LauncherSettings.DataDirectory, "modified-library"), true);
        const string id = "0123456789abcdeffedcba98765432aa";
        VrPlaySession.Stage(game, proxy, id, build: build);
        var lease = File.ReadAllText(Path.Combine(game, Installation.PlayLease));
        Check(GameBuilds.CachedHash(target) == hash && File.ReadAllBytes(Path.Combine(game, "d3d11.dll")).SequenceEqual(new byte[] { 4, 5, 6 }) &&
              lease.Contains("\"Build\":\"steam-modified\"") && lease.Contains("\"ExecutableHash\":\"" + hash + "\""), "staged beside the unchanged copy");
        Check(VrPlaySession.Recover(game) && GameBuilds.CachedHash(target) == hash &&
              Directory.EnumerateFiles(game).Select(Path.GetFileName).SequenceEqual([GameBuilds.Steam.Executable]), "restored");
        LeftoverTests.Renderer(game, build!, (condition, detail) => Check(condition, detail));
        // Another link time is not a supported build at all.
        BitConverter.TryWriteBytes(exe.AsSpan(0x88), GameBuilds.Steam.PeTimestamp + 1);
        File.WriteAllBytes(target, exe);
        Check(Installation.Build(game) is null && !Installation.GameExists(game), "an unknown build is refused");
        Directory.Delete(game, true);
        Directory.Delete(package, true);
    }

    // With GASVR_TEST_CLASSIC set to the 2014 GRIDAutosport.exe (read only): a copy in a folder
    // outside any Steam library is a usable installation that starts directly, and a VR session
    // stages its VR copy and restores the original.
    private static void ClassicGame(string? exe)
    {
        if (string.IsNullOrEmpty(exe)) { Console.WriteLine("2014 build checks skipped (set GASVR_TEST_CLASSIC)."); return; }
        var game = Path.Combine(LauncherSettings.DataDirectory, "classic-2014-test");
        if (Directory.Exists(game)) Directory.Delete(game, true);
        Directory.CreateDirectory(game);
        var target = Path.Combine(game, "GRIDAutosport.exe");
        File.Copy(exe, target);
        Check(GameBuilds.Detect(game) == GameBuilds.Classic2014 && Installation.GameExists(game));
        // A package's renderer folder: gasxr.dll (Steam) and 2014\d3d11.dll (this build).
        var package = Path.Combine(LauncherSettings.DataDirectory, "renderer-test");
        if (Directory.Exists(package)) Directory.Delete(package, true);
        Directory.CreateDirectory(Path.Combine(package, "2014"));
        var bridge = Path.Combine(package, "gasxr.dll");
        File.WriteAllBytes(bridge, [1, 2, 3]);
        Check(Installation.VrLaunchProblem(game, bridge, bridge)!.Contains(@"renderer\2014\d3d11.dll"));
        var proxy = Installation.RendererFor(GameBuilds.Classic2014, bridge);
        Check(proxy == Path.Combine(package, "2014", "d3d11.dll") && Installation.RendererFor(GameBuilds.Steam, bridge) == bridge);
        File.WriteAllBytes(proxy, [4, 5, 6]);
        Check(Installation.VrLaunchProblem(game, bridge, bridge) is null, Installation.VrLaunchProblem(game, bridge, bridge) ?? "");
        // Another mod's d3d11.dll in the folder (ReShade, for one) is never replaced.
        File.WriteAllBytes(Path.Combine(game, "d3d11.dll"), [7]);
        Check(Installation.VrLaunchProblem(game, bridge, bridge)!.Contains("A d3d11.dll is already in the game folder"));
        File.Delete(Path.Combine(game, "d3d11.dll"));
        var desktop = Installation.DesktopStartInfo(game);
        Check(desktop.FileName == target && desktop.WorkingDirectory == game && desktop.ArgumentList.SequenceEqual(["-noavx"]));
        const string id = "0123456789abcdeffedcba9876543210";
        // The executable stays unchanged; the bridge is the game folder's d3d11.dll.
        VrPlaySession.Stage(game, proxy, id, build: GameBuilds.Classic2014);
        Check(GameBuilds.CachedHash(target) == GameBuilds.Classic2014.StockSha256 && GameBuilds.Detect(game) == GameBuilds.Classic2014);
        Check(File.ReadAllBytes(Path.Combine(game, "d3d11.dll")).SequenceEqual(new byte[] { 4, 5, 6 }) && !File.Exists(Path.Combine(game, "gasxr.dll")));
        var lease = File.ReadAllText(Path.Combine(game, Installation.PlayLease));
        Check(lease.Contains("\"Build\":\"2014\"") && lease.Contains("\"BridgeFile\":\"d3d11.dll\""));
        Check(Installation.VrLaunchProblem(game, bridge, bridge)!.Contains("Restore original files"));
        Check(VrPlaySession.Recover(game));
        Check(GameBuilds.CachedHash(target) == GameBuilds.Classic2014.StockSha256);
        Check(Directory.EnumerateFiles(game).Select(Path.GetFileName).SequenceEqual(["GRIDAutosport.exe"]), string.Join(",", Directory.EnumerateFiles(game)));
        Directory.Delete(game, true);
        Directory.Delete(package, true);
        Console.WriteLine("2014 build: detected, staged as d3d11.dll beside the unchanged exe, and restored.");
    }

    // The same stock files in a plain folder use the direct renderer and stay unchanged.
    private static void DirectSteamCopy(string real)
    {
        var folder = Path.Combine(LauncherSettings.DataDirectory, "stock-copy");
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "GRIDAutosport.exe", GameBuilds.Steam.Executable })
            File.Copy(Path.Combine(real, name), Path.Combine(folder, name));
        var target = Path.Combine(folder, GameBuilds.Steam.Executable);
        var build = Installation.Build(folder);
        Check(Installation.GameExists(folder) && Program.InstallProblem(true, folder) is null);
        Check(build is { ThroughSteam: false, Modified: false, ProxyBridge: true } && build.StockSha256 == GameBuilds.Steam.StockSha256);
        Check(Installation.UntestedNotice(folder)?.Contains("directly") == true);
        var desktop = Installation.DesktopStartInfo(folder);
        Check(desktop.FileName == target && desktop.WorkingDirectory == folder && desktop.ArgumentList.Count == 0);

        var renderer = Path.Combine(LauncherSettings.DataDirectory, "stock-copy-renderer");
        Directory.CreateDirectory(Path.Combine(renderer, "2014"));
        var bridge = Path.Combine(renderer, "gasxr.dll");
        var proxy = Path.Combine(renderer, "2014", "d3d11.dll");
        File.WriteAllBytes(bridge, [1]);
        File.WriteAllBytes(proxy, [2]);
        Check(Installation.RendererFor(build!, bridge) == proxy && Installation.VrLaunchProblem(folder, bridge, bridge) is null);
        var dll = Path.Combine(folder, "d3d11.dll");
        File.WriteAllBytes(dll, [3]);
        Check(Installation.VrLaunchProblem(folder, bridge, bridge)!.Contains("already in the game folder"));
        File.Delete(dll);
        VrPlaySession.Stage(folder, proxy, "adce0123456789abcdef0123456789ab", build: build);
        Check(File.Exists(dll) && !File.Exists(Path.Combine(folder, "gasxr.dll")) &&
              GameBuilds.CachedHash(target) == GameBuilds.Steam.StockSha256 && Installation.SessionPending(folder));
        Check(GameBuilds.ById(build!.Id) == build && VrPlaySession.Recover(folder));
        Check(!File.Exists(dll) && !Installation.SessionPending(folder) && GameBuilds.CachedHash(target) == GameBuilds.Steam.StockSha256);
        Directory.Delete(folder, true);
        Directory.Delete(renderer, true);
    }

    // With GASVR_TEST_GAME set to a registered Steam installation (read only): the real catalog and flow patch,
    // then a full Practice stage and restore on a temporary copy of the AVX and flow.bin.
    private static void InstalledGame(string? real)
    {
        if (string.IsNullOrEmpty(real)) { Console.WriteLine("Installed-game checks skipped (set GASVR_TEST_GAME)."); return; }
        var installed = RaceSession.Load(real);
        Console.WriteLine($"Installed: {installed.Cars.Count} cars, {installed.Tracks.Count} routes.");
        Check(installed.Cars.Count >= 80 && installed.Tracks.Count >= 100 && installed.Cars.All(c => c.Class != "Other"));
        // Career details: the game's save codec starts from the real executable and rejects a damaged
        // directory; with GASVR_TEST_CAREER (a save folder, read only) it reads that career's label.
        if (CareerSaves.UnicornPath() == null) Console.WriteLine("Career reader checks skipped (run tools/Stage-CareerRuntime.ps1).");
        else
        {
            var damagedCareer = Path.Combine(Path.GetTempPath(), "gasvr-damaged-career-" + Environment.ProcessId);
            Directory.CreateDirectory(damagedCareer);
            var damaged = new byte[416]; new Random(7).NextBytes(damaged);
            File.WriteAllBytes(Path.Combine(damagedCareer, CareerSaves.Directory), damaged);
            var rejected = CareerSaves.Read([damagedCareer], real)[damagedCareer];
            Console.WriteLine("Damaged career: " + rejected.Error);
            Check(rejected.Summary == null && rejected.Error != null && !rejected.Error.Contains("stopped"), rejected.Error);
            Directory.Delete(damagedCareer, true);
            if (Environment.GetEnvironmentVariable("GASVR_TEST_CAREER") is { Length: > 0 } career)
            {
                var read = CareerSaves.Read([career], real)[career];
                Console.WriteLine("Career: " + (read.Summary?.Text ?? read.Error));
                Check(read.Summary?.CareerRaces != null, read.Error);
                // 100% complete career on a copy: written by the game's codec, read back with the same label.
                var completed = Path.Combine(Path.GetTempPath(), "gasvr-completed-career-" + Environment.ProcessId);
                Directory.CreateDirectory(completed);
                foreach (var name in new[] { CareerCompletion.ProgressFile, CareerCompletion.SettingsFile, CareerSaves.Directory })
                    File.Copy(Path.Combine(career, name), Path.Combine(completed, name), true);
                CareerSaves.Complete(completed, real);
                var after = CareerSaves.Read([completed], real)[completed];
                Console.WriteLine("Completed career: " + (after.Summary?.Text ?? after.Error));
                Check(after.Summary?.Label == read.Summary?.Label, after.Error);
                if (Environment.GetEnvironmentVariable("GASVR_TEST_KEEP_COMPLETED") != "1") Directory.Delete(completed, true);
            }
        }
        var stockFlow = File.ReadAllBytes(Path.Combine(real, "system", "flow.bin"));
        var guarded = PracticeFlow.Guarded(stockFlow);
        Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(guarded)) == PracticeFlow.GuardedSha256);

        Check(Installation.Build(real) == GameBuilds.Steam, "the registered stock AVX executable still starts through Steam");
        var desktop = Installation.DesktopStartInfo(real);
        Check(desktop.FileName == "steam://rungameid/" + Installation.AppId ||
              desktop.ArgumentList.SequenceEqual(["-applaunch", Installation.AppId]), "stock desktop launch uses the Steam app ID");
        DirectSteamCopy(real);
        var game = FakeGame("stage-library");
        File.Copy(Path.Combine(real, "GRIDAutosport_avx.exe"), Path.Combine(game, "GRIDAutosport_avx.exe"));
        Check(Installation.Build(game) == GameBuilds.DirectSteam, "a copied manifest outside registered libraries does not launch Steam");
        Directory.CreateDirectory(Path.Combine(game, "system"));
        File.WriteAllBytes(Path.Combine(game, "system", "flow.bin"), stockFlow);
        var bridge = Path.Combine(LauncherSettings.DataDirectory, "bridge-test.dll");
        File.WriteAllBytes(bridge, [1, 2, 3]);
        const string id = "fedcba9876543210fedcba9876543210";
        var session = RaceSession.SessionXml(new Choices(LaunchMode: "Practice"), RaceSession.Load(game), 1);
        VrPlaySession.Stage(game, bridge, id, session);
        Check(File.ReadAllBytes(Path.Combine(game, "GASVR_" + id + ".xml")).SequenceEqual(session));
        Check(File.ReadAllBytes(Path.Combine(game, "system", "flow.bin")).SequenceEqual(guarded));
        Check(File.Exists(Path.Combine(game, "gasxr.dll")) && File.Exists(Path.Combine(game, Installation.PlayLease)));
        Check(Program.InstallProblem(false, game)!.Contains("Restore original files"));
        Check(VrPlaySession.Recover(game));
        Check(File.ReadAllBytes(Path.Combine(game, "system", "flow.bin")).SequenceEqual(stockFlow));
        Check(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(game, "GRIDAutosport_avx.exe")))) == VrPlaySession.StockSha256);
        Check(Directory.EnumerateFiles(game).Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(["GRIDAutosport.exe", "GRIDAutosport_avx.exe"]), string.Join(",", Directory.EnumerateFiles(game)));
        Check(!Directory.EnumerateFiles(Path.Combine(LauncherSettings.DataDirectory, "sessions", id)).Any(f => f.EndsWith(".bin") || f.EndsWith(".exe")));
        // A flow.bin changed during the session is preserved with its backup and lease.
        VrPlaySession.Stage(game, bridge, id.Replace('f', 'e'), session);
        File.WriteAllBytes(Path.Combine(game, "system", "flow.bin"), [9]);
        Check(Throws<IOException>(() => VrPlaySession.Recover(game)) && File.Exists(Path.Combine(game, Installation.PlayLease)));
        File.WriteAllBytes(Path.Combine(game, "system", "flow.bin"), guarded);
        Check(VrPlaySession.Recover(game) && File.ReadAllBytes(Path.Combine(game, "system", "flow.bin")).SequenceEqual(stockFlow));
        // Graphics preset: the player's settings file (the self-test fixture) carries the preset for
        // the session and comes back afterwards, also when the game rewrote it meanwhile.
        var settings = File.ReadAllBytes(GraphicsCatalog.ConfigPath);
        var potato = GraphicsCatalog.ApplyPreset(GraphicsCatalog.Potato, "game", 100);
        var plan = VrPlaySession.PlanGraphics(new Choices(GraphicsQuality: potato.Quality, VrMsaa: potato.Msaa))!;
        var graphicsId = id.Replace('f', 'd');
        VrPlaySession.Stage(game, bridge, graphicsId, null, null, plan);
        Check(File.ReadAllBytes(GraphicsCatalog.ConfigPath).SequenceEqual(plan.Staged));
        Check(VrPlaySession.Recover(game) && File.ReadAllBytes(GraphicsCatalog.ConfigPath).SequenceEqual(settings));
        Check(!Directory.EnumerateFiles(Path.GetDirectoryName(GraphicsCatalog.ConfigPath)!).Any(f => f.EndsWith(".tmp")));
        Check(!File.Exists(Path.Combine(LauncherSettings.DataDirectory, "sessions", graphicsId, "original-hardware-settings.xml")));
        graphicsId = id.Replace('f', 'c');
        VrPlaySession.Stage(game, bridge, graphicsId, null, null, plan);
        File.WriteAllText(GraphicsCatalog.ConfigPath, "<hardware_settings_config changed=\"in-game\" />");
        Check(VrPlaySession.Recover(game) && File.ReadAllBytes(GraphicsCatalog.ConfigPath).SequenceEqual(settings));
        Check(File.ReadAllText(Path.Combine(LauncherSettings.DataDirectory, "sessions", graphicsId, "session-hardware-settings.xml")).Contains("in-game"));
        // A lease naming another settings file is refused and preserved.
        graphicsId = id.Replace('f', 'b');
        VrPlaySession.Stage(game, bridge, graphicsId, null, null, plan with { Path = GraphicsCatalog.ConfigPath });
        var lease = Path.Combine(game, Installation.PlayLease);
        File.WriteAllText(lease, File.ReadAllText(lease).Replace(System.Text.Json.JsonEncodedText.Encode(GraphicsCatalog.ConfigPath).ToString(), System.Text.Json.JsonEncodedText.Encode(GraphicsCatalog.ConfigPath + ".other").ToString()));
        Check(Throws<IOException>(() => VrPlaySession.Recover(game)) && File.Exists(lease));
        File.WriteAllText(lease, File.ReadAllText(lease).Replace(System.Text.Json.JsonEncodedText.Encode(GraphicsCatalog.ConfigPath + ".other").ToString(), System.Text.Json.JsonEncodedText.Encode(GraphicsCatalog.ConfigPath).ToString()));
        Check(VrPlaySession.Recover(game) && File.ReadAllBytes(GraphicsCatalog.ConfigPath).SequenceEqual(settings));
        DrivingControlsTests.Installed(real, game, bridge, (condition, detail) => Check(condition, detail));
        LeftoverTests.Executable(game, bridge, (condition, detail) => Check(condition, detail));
        Directory.Delete(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(game)))!, true);
    }

    private static void Form(string output)
    {
        LauncherSettings.SaveWindow(new LauncherWindow(AdvancedView: true));
        using var form = new MainForm(null, null, null) { ShowInactive = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) };
        Check(form.Tabs.TabPages.Cast<TabPage>().Select(p => p.Text).SequenceEqual(["Launcher", "Graphics", "Controls", "Settings", "Profile"]));
        foreach (var name in new[] { "LaunchDesktop", "LaunchVR", "SaveSettings", "RestoreOriginalFiles", "OpenLogs", "LogHistory", "HeadsetLogs", "HelpAbout", "SessionStatus", "SessionNotice" })
            Check(form.Controls.Find(name, true).Length == 1, name);
        Check(!Find<Button>(form, "LaunchVR").Enabled && !Find<Button>(form, "LaunchDesktop").Enabled && !Find<Button>(form, "SaveSettings").Enabled);
        Check(!Find<Button>(form, "EndSession").Visible); // Only while a VR session runs.
        Check(Find<SelectableStatusText>(form, "SessionStatus").Text.Contains("GRID Autosport folder"));
        var sections = form.SectionHeaders.Select(h => h.Title).ToArray();
        Check(sections.SequenceEqual(["Session", "Before you launch", "Practice and Race", "Graphics preset", "VR rendering", "Desktop", .. CockpitTexturePack.Current is null ? Array.Empty<string>() : ["Cockpit textures"], "VR HUD", "VR screen", "Quality settings", "Keyboard shortcuts", "Controller / wheel buttons", "Recenter alignment", "Driving controls", "Force feedback", "Cockpit steering wheel", "Seat position", "Panel controls", "Paths and runtime", "Diagnostics", "Headset check", "VR compatibility", "Launcher preferences", "Career profiles", "Play", "Performance", "Controls & comfort"]));
        Check(Find<Button>(form, "RecenterKey").Text == "F10" && Find<Label>(form, "RecenterHint").Text.Contains("Press F10"));
        Check(Find<Button>(form, "FlatScreenKey").Text == "F6" && Find<Label>(form, "FlatScreenHint").Text.Contains("Press F6") &&
              Find<Label>(form, "FlatScreenDeviceHint").Text == "No controller / wheel button." && !Find<Button>(form, "ClearFlatScreenDevice").Enabled);
        Check(Find<Label>(form, "VrResolutionSummary").Text.Contains("Refresh headset"));
        { var runtimes = Find<ComboBox>(form, "VrRuntime"); Check(runtimes.GetItemText(OpenXrRuntimes.Default) == "OpenXR (system Default)" && runtimes.GetItemText(OpenXrRuntimes.Vdxr) == "VDXR"); }
        form.UseHeadset(Quest3);
        Check(Find<Label>(form, "VrResolutionSummary").Text.Contains("Meta Quest 3"));
        // Session: Normal by default; Practice enables car, track and laps; Race also the opponents.
        Check(Find<ComboBox>(form, "LaunchMode").Text == "Normal" && !Find<ComboBox>(form, "SessionCar").Enabled && !Find<NumericUpDown>(form, "Opponents").Enabled);
        Check(!Find<CheckBox>(form, "VrCockpit").Enabled); // Practice / Race only.
        // Force feedback sliders follow "Use launcher force feedback".
        Check(!Find<CheckBox>(form, "ForceFeedbackOverride").Checked && !Find<ValueSlider>(form, "ForceFeedbackWeight").Enabled);
        Find<CheckBox>(form, "ForceFeedbackOverride").Checked = true;
        Check(Find<ValueSlider>(form, "ForceFeedbackWeight").Enabled && Find<ValueSlider>(form, "ForceFeedbackVibration").Enabled);
        Find<CheckBox>(form, "ForceFeedbackOverride").Checked = false;
        form.UseCatalog(new([new("sls", "Mercedes-Benz SLS AMG GT3", "Endurance", ["user", "03"]), new("r8l", "Audi R8 LMS Ultra", "Endurance", ["user"])],
            [new("cities/san_francisco/route_0", "cities", "san_francisco", "route_0", "San Francisco — route 0 (street)"), new("circuits/bathurst/route_0", "circuits", "bathurst", "route_0", "Mount Panorama — route 0"),
             new("circuits/brands_hatch/route_0", "circuits", "brands_hatch", "route_0", "Brands Hatch — route 0", true)]));
        Check(Find<ComboBox>(form, "SessionCar").Text.StartsWith("Mercedes") && Find<ComboBox>(form, "SessionTrack").Text.StartsWith("San Francisco"));
        form.Show();
        Application.DoEvents();
        try
        {
            // Editing a choice enables Save settings; saving writes it and disables Save again.
            var hud = Find<CheckBox>(form, "HudFollowView");
            hud.Checked = true;
            Check(Find<Button>(form, "SaveSettings").Enabled && Find<SelectableStatusText>(form, "SessionNotice").Text.Contains("Unsaved"));
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load().HudFollowView && !Find<Button>(form, "SaveSettings").Enabled);
            Find<RenderScaleSlider>(form, "VrRenderScale").Value = 150;
            Check(Find<Button>(form, "SaveSettings").Enabled && Find<Label>(form, "VrResolutionSummary").Text.Contains("4608 × 4896 per eye at 150%"));
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load().VrRenderScale == 150);
            // Field of view and Crop: the summary shows the cropped eye; both are saved.
            Find<RenderScaleSlider>(form, "VrFieldOfView").Value = 50;
            Check(Find<Button>(form, "SaveSettings").Enabled && Find<Label>(form, "VrResolutionSummary").Text.Contains("2304 × 2448 per eye at 150%, field of view 50% wide and 50% high"),
                  Find<Label>(form, "VrResolutionSummary").Text);
            var crop = Find<ComboBox>(form, "VrFieldOfViewCrop");
            crop.SelectedIndex = 1;
            Check(Find<Label>(form, "VrResolutionSummary").Text.Contains("4608 × 2448 per eye at 150%, field of view 100% wide and 50% high"));
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { VrFieldOfView: 50, VrFieldOfViewCrop: FieldOfView.Vertical } && !Find<Button>(form, "SaveSettings").Enabled);
            Find<RenderScaleSlider>(form, "VrFieldOfView").Value = 100; crop.SelectedIndex = 0;
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { VrFieldOfView: 100, VrFieldOfViewCrop: FieldOfView.All });
            // VR HUD: Show HUD off disables the parts; parts and distance are saved.
            Check(Find<FlowLayoutPanel>(form, "HudParts").Enabled && Find<DistanceSlider>(form, "HudDistance").Value == 1m);
            Find<CheckBox>(form, "HudShow").Checked = false;
            Check(!Find<FlowLayoutPanel>(form, "HudParts").Enabled && Find<Button>(form, "SaveSettings").Enabled);
            Find<CheckBox>(form, "HudShow").Checked = true;
            Find<CheckBox>(form, "HudMinimap").Checked = false;
            Find<DistanceSlider>(form, "HudDistance").Value = 3.5m;
            Find<DistanceSlider>(form, "ScreenDistance").Value = 4m;
            Find<CheckBox>(form, "Intro3D").Checked = true;
            Find<Button>(form, "SaveSettings").PerformClick();
            // Controls -> Seat saves the chosen car's position at once.
            var seatCar = Find<ComboBox>(form, "SeatCar");
            if (seatCar.Items.Count > 0)
            {
                seatCar.SelectedItem = seatCar.Items.Cast<CarItem>().First(c => c.Id == "sls");
                Find<NumericUpDown>(form, "SeatUp").Value = 2.5m;
                Find<NumericUpDown>(form, "SeatForward").Value = -1m;
                Check(SeatAdjustments.Load().GetValueOrDefault("sls") == new SeatOffset(0, 25, -10));
                Find<NumericUpDown>(form, "SeatUp").Value = 0;
                Find<NumericUpDown>(form, "SeatForward").Value = 0;
                Check(!SeatAdjustments.Load().ContainsKey("sls"));
            }
            Check(LauncherSettings.Load() is { HudShow: true, HudMinimap: false, HudDial: true, HudDistance: 3.5m, ScreenDistance: 4m, Intro3D: true });
            var mode = Find<ComboBox>(form, "LaunchMode");
            mode.SelectedIndex = 1;
            Check(Find<ComboBox>(form, "SessionCar").Enabled && Find<NumericUpDown>(form, "Laps").Enabled && !Find<NumericUpDown>(form, "Opponents").Enabled);
            Check(Find<CheckBox>(form, "VrCockpit").Enabled && Find<CheckBox>(form, "VrCockpit").Checked);
            Check(Find<Label>(form, "SessionSummary").Text.StartsWith("Practice: Mercedes-Benz SLS AMG GT3 at San Francisco"));
            mode.SelectedIndex = 2;
            Find<ComboBox>(form, "SessionTrack").SelectedIndex = 1;
            Find<ComboBox>(form, "OpponentCars").SelectedIndex = 1;
            Find<NumericUpDown>(form, "Opponents").Value = 4;
            Check(Find<NumericUpDown>(form, "Opponents").Enabled && Find<Label>(form, "SessionSummary").Text.Contains("Mount Panorama") &&
                  Find<Label>(form, "SessionSummary").Text.Contains("4 AI opponents (same discipline). Discipline: Endurance."));
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { LaunchMode: "Race", Car: "sls", Track: "circuits/bathurst/route_0", Opponents: 4, OpponentCars: "class", TimeOfDay: "day" });
            // Time of day: enabled on a route with a night version; Night is kept, showing Day, on a route without one.
            var time = Find<ComboBox>(form, "TimeOfDay");
            Check(!time.Enabled && time.Text == "Day");
            Find<ComboBox>(form, "SessionTrack").SelectedIndex = 2;
            Check(time.Enabled);
            time.SelectedIndex = 1;
            Check(Find<Label>(form, "SessionSummary").Text.Contains("Brands Hatch — route 0 at night,") && Find<Button>(form, "SaveSettings").Enabled);
            Find<ComboBox>(form, "SessionTrack").SelectedIndex = 1;
            Check(!time.Enabled && time.Text == "Day" && Find<Label>(form, "SessionSummary").Text.Contains("This route has no night version"));
            Find<ComboBox>(form, "SessionTrack").SelectedIndex = 2;
            Check(time.Enabled && time.Text == "Night");
            Find<ComboBox>(form, "SessionTrack").SelectedIndex = 1;
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { Track: "circuits/bathurst/route_0", TimeOfDay: "night" });
            // Launcher -> Difficulty: its editors follow the switch, and choices are saved.
            var sessionTabs = Find<TabControl>(form, "SessionTabs");
            Check(sessionTabs.TabPages.Cast<TabPage>().Select(p => p.Text).SequenceEqual(["Main", "Difficulty"]));
            Check(!Find<CheckBox>(form, "LauncherDifficulty").Checked && !Find<ComboBox>(form, "Transmission").Enabled && !Find<FlowLayoutPanel>(form, "Assists").Enabled);
            Check(Find<ComboBox>(form, "Transmission").Text == "Automatic" && Find<ComboBox>(form, "AiDifficulty").Text == "Medium" && Find<ComboBox>(form, "Flashbacks").Text == "5");
            Find<CheckBox>(form, "LauncherDifficulty").Checked = true;
            Check(Find<ComboBox>(form, "Transmission").Enabled && Find<FlowLayoutPanel>(form, "Assists").Enabled && Find<Button>(form, "SaveSettings").Enabled);
            Find<ComboBox>(form, "Transmission").SelectedIndex = 4;
            Find<ComboBox>(form, "AiDifficulty").SelectedIndex = 3;
            Find<ComboBox>(form, "Damage").SelectedIndex = 1;
            Find<ComboBox>(form, "Flashbacks").SelectedIndex = 6;
            Find<CheckBox>(form, "Abs").Checked = false;
            Find<CheckBox>(form, "SteeringAssist").Checked = true;
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { LauncherDifficulty: true, Transmission: "clutch", AiDifficulty: 3, FullDamage: false, Flashbacks: 6, Abs: false, SteeringAssist: true, TractionControl: true });
            // A saved car that is no longer installed stays chosen and is named in the summary.
            form.UseCatalog(new([new("r8l", "Audi R8 LMS Ultra", "Endurance", ["user"])], [new("circuits/bathurst/route_0", "circuits", "bathurst", "route_0", "Mount Panorama — route 0")]));
            Check(Find<ComboBox>(form, "SessionCar").SelectedItem is null && !Find<Button>(form, "SaveSettings").Enabled);
            Check(Find<Label>(form, "SessionSummary").Text.StartsWith("Race: sls at Mount Panorama"));
            // Changing the recenter key: click, then press it. System shortcuts are refused.
            var key = Find<Button>(form, "RecenterKey");
            form.Tabs.SelectedTab = form.Tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Controls");
            Application.DoEvents();
            key.PerformClick();
            Check(key.Text.StartsWith("Press") && !Find<Button>(form, "LaunchVR").Enabled);
            Check(form.CaptureRecenterKey(Keys.F4 | Keys.Alt) && key.Text.StartsWith("Press") && Find<SelectableStatusText>(form, "SessionNotice").Text.Contains("reserved"));
            Check(form.CaptureRecenterKey(Keys.F9 | Keys.Control) && key.Text == "Ctrl+F9" && Find<Button>(form, "SaveSettings").Enabled);
            Find<CheckBox>(form, "KeepHorizonLevel").Checked = false;
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { RecenterKey: 120, RecenterModifiers: 1, KeepHorizonLevel: false, LaunchMode: "Race", Car: "sls" });
            // The flat screen key the same way: not the recenter key; Backspace for none.
            var flatKey = Find<Button>(form, "FlatScreenKey");
            flatKey.PerformClick();
            Check(flatKey.Text.StartsWith("Press") && !Find<Button>(form, "LaunchVR").Enabled);
            Check(form.CaptureFlatKey(Keys.F9 | Keys.Control) && flatKey.Text.StartsWith("Press") && Find<SelectableStatusText>(form, "SessionNotice").Text.Contains("recenter key"));
            Check(form.CaptureFlatKey(Keys.Back) && flatKey.Text == "No key" && Find<Label>(form, "FlatScreenHint").Text.StartsWith("No key"));
            flatKey.PerformClick();
            Check(form.CaptureFlatKey(Keys.F5 | Keys.Shift) && flatKey.Text == "Shift+F5");
            key.PerformClick();
            Check(form.CaptureRecenterKey(Keys.F5 | Keys.Shift) && key.Text.StartsWith("Press") && Find<SelectableStatusText>(form, "SessionNotice").Text.Contains("flat screen key"));
            Check(form.CaptureRecenterKey(Keys.Escape) && key.Text == "Ctrl+F9");
            Find<Button>(form, "SaveSettings").PerformClick();
            Check(LauncherSettings.Load() is { FlatKey: 116, FlatModifiers: 4, RecenterKey: 120, RecenterModifiers: 1 });
            // Collapsing a section is remembered by title and restored.
            var headset = form.SectionHeaders.Single(h => h.Title == "Headset check");
            form.Tabs.SelectedTab = form.Tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Settings");
            Application.DoEvents();
            headset.PerformClick();
            Check(headset.Collapsed && form.WindowPreferences.CollapsedSections == "Headset check");
            Check(!Find<FlowLayoutPanel>(form, "HeadsetCheckActions").Visible);
            form.ApplyCollapsedSections(null);
            Check(!headset.Collapsed);
            foreach (var modern in new[] { true, false })
            {
                LauncherAppearance.Modern = modern; LauncherAppearance.Apply(form);
                foreach (var width in new[] { 900, 600 })
                {
                    form.ClientSize = new Size(LauncherAppearance.Px(form, width), LauncherAppearance.Px(form, 720));
                    foreach (TabPage page in form.Tabs.TabPages)
                    {
                        form.Tabs.SelectedTab = page;
                        form.PerformLayout(); Application.DoEvents();
                        using var preview = new Bitmap(form.Width, form.Height);
                        form.DrawToBitmap(preview, new Rectangle(Point.Empty, form.Size));
                        preview.Save(Path.Combine(output, $"launcher-{page.Text.ToLowerInvariant()}-{(modern ? "modern" : "classic")}-{width}.png"));
                        if (page.Text == "Settings")
                        {
                            page.ScrollControlIntoView(Find<Button>(form, "HeadsetLogs"));
                            Application.DoEvents();
                            form.DrawToBitmap(preview, new Rectangle(Point.Empty, form.Size));
                            preview.Save(Path.Combine(output, $"launcher-log-history-{(modern ? "modern" : "classic")}-{width}.png"));
                            page.AutoScrollPosition = Point.Empty;
                        }
                    }
                }
            }
            // Graphics → VR rendering scrolled into view, with a cropped field of view.
            LauncherAppearance.Modern = true; LauncherAppearance.Apply(form);
            form.ClientSize = new Size(LauncherAppearance.Px(form, 900), LauncherAppearance.Px(form, 720));
            form.Tabs.SelectedTab = form.Tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Graphics");
            var fieldOfView = Find<RenderScaleSlider>(form, "VrFieldOfView");
            var fieldOfViewBefore = fieldOfView.Value;
            fieldOfView.Value = 70;
            form.PerformLayout(); Application.DoEvents();
            Control? scroller = fieldOfView.Parent;
            while (scroller is not null && !(scroller is ScrollableControl { AutoScroll: true })) scroller = scroller.Parent;
            (scroller as ScrollableControl)?.ScrollControlIntoView(Find<Label>(form, "VrResolutionSummary"));
            (scroller as ScrollableControl)?.ScrollControlIntoView(Find<ComboBox>(form, "VrFieldOfViewCrop"));
            Application.DoEvents();
            using (var rendering = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(rendering, new Rectangle(Point.Empty, form.Size));
                rendering.Save(Path.Combine(output, "launcher-graphics-vr-rendering-modern-900.png"));
            }
            fieldOfView.Value = fieldOfViewBefore;
            // Controls → Driving and the bindings window with the Xbox preset.
            LauncherAppearance.Modern = true; LauncherAppearance.Apply(form);
            form.ClientSize = new Size(LauncherAppearance.Px(form, 900), LauncherAppearance.Px(form, 720));
            var preset = new DrivingControls { Enabled = true };
            preset.ApplyXboxPreset(); preset.Save();
            form.UpdateDrivingSummary();
            form.Tabs.SelectedTab = form.Tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Controls");
            var controlTabs = Find<TabControl>(form, "ControlTabs");
            controlTabs.SelectedTab = controlTabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Driving");
            form.PerformLayout(); Application.DoEvents();
            Check(Find<Label>(form, "DrivingSummary").Text.StartsWith("On: ") && Find<Label>(form, "DrivingSummary").Text.Contains("Xbox controller"));
            using (var driving = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(driving, new Rectangle(Point.Empty, form.Size));
                driving.Save(Path.Combine(output, "launcher-controls-driving-modern-900.png"));
            }
            // Launcher → Difficulty.
            form.Tabs.SelectedTab = form.Tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Launcher");
            var difficultyTabs = Find<TabControl>(form, "SessionTabs");
            difficultyTabs.SelectedTab = difficultyTabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Difficulty");
            form.PerformLayout(); Application.DoEvents();
            using (var difficulty = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(difficulty, new Rectangle(Point.Empty, form.Size));
                difficulty.Save(Path.Combine(output, "launcher-difficulty-modern-900.png"));
            }
            difficultyTabs.SelectedIndex = 0;
            form.Tabs.SelectedTab = form.Tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Controls");
            controlTabs.SelectedTab = controlTabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Seat");
            form.PerformLayout(); Application.DoEvents();
            if (Find<ComboBox>(form, "SeatCar").Items.Count > 0)
            {
                // Reset this car, with the page shown (a hidden button does not click).
                Find<NumericUpDown>(form, "SeatRight").Value = 1.5m;
                Check(SeatAdjustments.Load().ContainsKey(((CarItem)Find<ComboBox>(form, "SeatCar").SelectedItem!).Id));
                Find<Button>(form, "ResetSeat").PerformClick();
                Check(SeatAdjustments.Load().Count == 0 && Find<NumericUpDown>(form, "SeatRight").Value == 0);
            }
            using (var seat = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(seat, new Rectangle(Point.Empty, form.Size));
                seat.Save(Path.Combine(output, "launcher-controls-seat-modern-900.png"));
            }
            using (var bindings = new DrivingControlsForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) })
            {
                LauncherAppearance.Apply(bindings);
                bindings.Show(); bindings.PerformLayout(); Application.DoEvents();
                using var image = new Bitmap(bindings.Width, bindings.Height);
                bindings.DrawToBitmap(image, new Rectangle(Point.Empty, bindings.Size));
                image.Save(Path.Combine(output, "driving-controls-modern.png"));
                bindings.Hide();
            }
            File.Delete(DrivingControls.SettingsPath);
        }
        finally { form.Hide(); }
    }

    private static T Find<T>(Control root, string name) where T : Control => (T)root.Controls.Find(name, true).Single();

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }

    private static void Check(bool condition, string? detail = null, [CallerArgumentExpression(nameof(condition))] string? expression = null, [CallerLineNumber] int line = 0)
    {
        if (condition) return;
        ++failures;
        Console.Error.WriteLine($"FAIL line {line}: {expression}{(detail is null ? "" : " (" + detail + ")")}");
    }
}
